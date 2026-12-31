using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace CloudCoreMediaPlayer;

public partial class MainWindow
{
    private void PresetButtons(Window owner,Panel bar,string kind,Func<EqualizerPreset> capture,Action<EqualizerPreset> apply)
    {
        const string format = "CC Player equalizer preset|*.cceq";
        void Transfer(bool save)
        {
            FileDialog file = save ? new SaveFileDialog { FileName=kind==EqualizerPreset.Pro?"Pro audio":"Classic EQ",
                OverwritePrompt=true,DefaultExt=".cceq" } : new OpenFileDialog { CheckFileExists=true };
            file.Filter=format;
            file.AddToRecent=!_prefs.PrivateMode;
            if(file.ShowDialog(owner)!=true) return;
            try
            {
                if(save)
                {
                    if(!file.FileName.EndsWith(".cceq",StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Choose a .cceq file.");
                    capture().Write(file.FileName);
                }
                else apply(EqualizerPreset.Read(file.FileName,kind));
            }
            catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or JsonException)
            {
                string hint=kind==EqualizerPreset.Pro ? "31-band" : "10-band";
                MessageBox.Show(owner,save ? "Choose a writable .cceq file." : $"Choose a valid {hint} CC Player preset.",
                    "Equalizer preset",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        }
        bar.Children.Add(MusicButton("Import preset",()=>Transfer(false)));
        bar.Children.Add(MusicButton("Export preset",()=>Transfer(true)));
    }
}
