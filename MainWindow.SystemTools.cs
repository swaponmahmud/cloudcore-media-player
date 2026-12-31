using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private UpdateInstaller? _prepared;
    private Version? _preparedVersion;
    private CancellationTokenSource? _stage;
    private bool _rollbackPending;

    private void AddSystemTools(ContextMenu menu)
    {
        Add(menu,"Private mode",()=>ChangePrivacy(!_prefs.PrivateMode),_prefs.PrivateMode);
        Add(menu,"Protected library…",UnlockList);
        Add(menu,"Pause & minimize    Ctrl+Shift+H",BossKey);
        Line(menu);
        var decoder=new MenuItem {Header="GPU decoder"};
        foreach(var (label,id) in new[]{("Automatic","any"),("Direct3D 11","d3d11va"),("DXVA 2","dxva2"),("Software","none")})
        {
            var node=new MenuItem{Header=label,IsChecked=_prefs.Decoder==id};
            node.Click+=(_,_)=>{
                _prefs.Decoder=id;_hardware=id!="none";SaveSession();
                Notice("Requested decoder applies on next play. Hardware support varies by codec.");
            };
            decoder.Items.Add(node);
        }
        menu.Items.Add(decoder);
        Add(menu,"Low memory mode",()=>{
            _prefs.LowMemory=!_prefs.LowMemory;
            DropIncoming(); UpdateMusicClock();HideThumbnail();_frames.Clear();SaveSession();
            Notice(_prefs.LowMemory?"Hover previews and track preloading disabled.":"Previews and transitions restored.");
        },_prefs.LowMemory);
        Add(menu,"Recover interrupted playback",()=>{
            _prefs.CrashRecovery=!_prefs.CrashRecovery;
            Checkpoint();SaveSession();
            Notice("Automatic recovery uses local files with history enabled.");
        },_prefs.CrashRecovery);
        if(!PlayerData.Portable)
        {
            Add(menu,"Explorer video thumbnails…",ConfigureThumbnails,ExplorerVideo.Enabled);
            Line(menu);
            Add(menu,"Download updates in background",()=>{
                _prefs.AutoDownload=!(_prefs.UpdateAlerts && _prefs.AutoDownload);
                if(_prefs.AutoDownload)
                {
                    _prefs.UpdateAlerts=true;
                    _prefs.LastChecked=DateTime.MinValue;
                    if(!_testing) _=CheckOnStartup();
                }
                else ClearDownload();
                SaveSession();
                Notice(_prefs.AutoDownload?"Automatic downloads on. Confirm installation in About.":"Automatic downloads off.");
            },_prefs.AutoDownload && _prefs.UpdateAlerts);
            if(_prepared!=null) Add(menu,"Install downloaded update…",()=>OfferPrepared());
            Add(menu,"Roll back to previous version…",Rollback);
        }
    }

    private void ConfigureThumbnails()
    {
        bool enable=!ExplorerVideo.Enabled;
        var detail=enable
            ?"Use the Windows thumbnail provider for video extensions with no assigned handler? Previews depend on installed Windows codecs."
            :"Remove the video thumbnail mappings added by CC Player?";
        if(MessageBox.Show(this,detail,"Explorer video thumbnails",MessageBoxButton.YesNo)!=MessageBoxResult.Yes) return;
        try { int n=ExplorerVideo.Change(enable);Notice($"{n} thumbnail mappings changed. Refresh Explorer."); }
        catch(Exception e){Notice(e.Message);}
    }

    private void ChangePrivacy(bool privacy)
    {
        if(privacy==_prefs.PrivateMode) return;
        if(privacy) { SavePosition();SaveSession(); }
        else { StopPlayback();_items.Clear(); }
        if (privacy) { CancelLyrics(); CancelCover(); }
        _prefs.PrivateMode=privacy;
        EndSession();_resume=0;
        if(!privacy)
        {
            if(_prefs.KeepQueue)
                foreach(var file in _prefs.Queue) _items.Add(new MediaItem(file,Path.GetFileNameWithoutExtension(file)));
            Queue.SelectedItem=_items.FirstOrDefault(i=>i.Source==_prefs.LastSelection);
            RefreshSkin();
        }
        SaveSession();
        Notice(privacy?"Private mode on. Queue, history and playback recovery paused.":"Private queue cleared. History settings restored.");
    }

    private void UnlockList()
    {
        string path=Path.Combine(PlayerData.Root,"library.ccl");
        bool exists=File.Exists(path);
        var panel=new StackPanel {Margin=new Thickness(22)};
        var win=Dialog("Protected library",panel);
        Hint(panel,"The encrypted list hides file paths while locked. Original files remain readable in Explorer. Playback opens in private mode.");
        Hint(panel,exists?"Enter your PIN":"Create a PIN of 6–16 digits. A lost PIN cannot be recovered.");
        PasswordBox Code()
        {
            var box=new PasswordBox{Padding=new Thickness(9),MaxLength=16,Background=(Brush)FindResource("Line"),
                Foreground=(Brush)FindResource("Ink"),BorderThickness=new Thickness(0)};
            panel.Children.Add(box);
            return box;
        }
        var first=Code();
        PasswordBox? second=null;
        if(!exists) {Hint(panel,"Confirm PIN");second=Code();}
        var message=Hint(panel,"");
        var enter=MusicButton(exists?"Unlock":"Create library",null,true);
        enter.IsDefault=true;panel.Children.Add(enter);
        string code="";
        string[]? files=null;
        enter.Click+=async (_,_)=>{
            code=first.Password;
            if(!ProtectedList.Accepts(code)||second!=null && code!=second.Password)
            {message.Text="Use 6–16 matching digits.";return;}
            enter.IsEnabled=false;
            try
            {
                files=await Task.Run(()=>{
                    if(!exists) ProtectedList.Save(path,code,[],false);
                    return ProtectedList.Read(path,code);
                });
                if(win.IsVisible) win.DialogResult=true;
            }
            catch(Exception){message.Text="Incorrect PIN or library unavailable.";enter.IsEnabled=true;}
        };
        if(win.ShowDialog()!=true || files==null) return;
        first.Clear();second?.Clear();
        var view=new StackPanel{Margin=new Thickness(20)};
        var library=Dialog("Protected library",view);library.Width=650;
        var note=Hint(view,"Select files to add or remove. Originals stay in place.");
        var list=CollectionList(view,240);
        var bar=new WrapPanel();view.Children.Add(bar);
        var entries=files.ToList();list.ItemsSource=entries;
        async void Store(List<string> changed)
        {
            bar.IsEnabled=false;
            try
            {
                await Task.Run(()=>ProtectedList.Save(path,code,changed,true));entries=changed;
                list.ItemsSource=entries;note.Text="Encrypted list saved.";
            }
            catch(Exception){note.Text="Could not save the list. Check free space and permissions.";}
            finally {bar.IsEnabled=true;}
        }
        bar.Children.Add(MusicButton("Add files",()=>{
            var choose=new OpenFileDialog{Filter=MediaFiles.Filter,Multiselect=true,AddToRecent=false};
            if(choose.ShowDialog(library)==true)
                Store(entries.Concat(choose.FileNames.Where(PlayerData.Local)).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        }));
        bar.Children.Add(MusicButton("Remove",()=>{
            if(list.SelectedItem is string file) Store(entries.Where(x=>x!=file).ToList());
        }));
        bar.Children.Add(MusicButton("Play privately",()=>{
            if(list.SelectedItem is not string file || !File.Exists(file)) {note.Text="Select an available file.";return;}
            library.Close();ChangePrivacy(true);StopPlayback();_items.Clear();
            Import([file],true);_folderSource=null;
        },true));
        bar.Children.Add(MusicButton("Lock",library.Close));
        library.ShowDialog();
    }

    private void ClearDownload()
    {
        _stage?.Cancel();
        _prepared?.Dispose();_prepared=null;_preparedVersion=null;
        InfoButton.Content=T("About");
    }
    private async Task<bool> StageUpdate(PlayerUpdate next)
    {
        if(_stage!=null || _prepared!=null) return true;
        using var source=CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _stage=source;
        UpdateInstaller? pending=null;
        try
        {
            pending=new UpdateInstaller();
            InfoButton.Content="Downloading…";
            await pending.PrepareAsync(GitHubUpdates.Shared,next,null,source.Token);
            source.Token.ThrowIfCancellationRequested();
            if(!_prefs.AutoDownload || !_prefs.UpdateAlerts) return false;
            _prepared=pending;pending=null;_preparedVersion=next.Version;
            InfoButton.Content="Install update";
            Notice($"Version {next.Version} verified. Open About when ready to install.",12000);
            return true;
        }
        catch(Exception){return source.IsCancellationRequested;}
        finally {pending?.Dispose();_stage=null;}
    }

    private bool OfferPrepared()
    {
        if(_prepared==null) return false;
        if(MessageBox.Show(this,$"Install the downloaded CC Player {_preparedVersion} update now? This closes the player.",
            "Software updates",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes) return false;
        try { _prepared.Start(); Dispatcher.InvokeAsync(Close); }
        catch(Exception){Notice("Could not start the verified installer. Try again in About.");}
        return true;
    }

    private async void Rollback()
    {
        if(_rollbackPending) return;
        _rollbackPending=true;
        try
        {
            var token=_lifetime.Token;
            var previous=await GitHubUpdates.Shared.CheckAsync(typeof(MainWindow).Assembly.GetName().Version!,
                _prefs.PreviewUpdates,token,previous:true);
            if(token.IsCancellationRequested) return;
            if(previous==null) { Notice("No older installer is available on this update channel.");return; }
            var dialog=new SaveFileDialog{FileName=$"CCPlayer-{previous.Version}-Setup.exe",Filter="Setup|*.exe",
                Title="Save a verified previous installer. Use a new file name."};
            if(dialog.ShowDialog(this)!=true) return;
            using var installer=new UpdateInstaller();
            Notice("Verifying the previous version…",60000);
            await installer.PrepareAsync(GitHubUpdates.Shared,previous,null,token);
            token.ThrowIfCancellationRequested();
            installer.SaveVerifiedCopy(dialog.FileName);
            Notice("Previous installer saved.");
            if(MessageBox.Show(this,$"CC Player {previous.Version} saved at\n{dialog.FileName}\n\nBack up your profile before downgrading. Close CC Player, uninstall the newer version, then run the saved setup. Open Windows Apps settings now?",
                "Roll back",MessageBoxButton.YesNo,MessageBoxImage.Information)==MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo("ms-settings:appsfeatures"){UseShellExecute=true})?.Dispose();
        }
        catch(Exception ex){if(!_lifetime.IsCancellationRequested) Notice("Rollback could not finish. "+ex.Message,9500);}
        finally{_rollbackPending=false;}
    }
}
