namespace CloudCoreMediaPlayer;

internal static partial class Program
{
    // Use a private model, never write file associations on a developer machine.
    private sealed class TestClasses : MediaClassInstaller.IClasses
    {
        internal readonly Dictionary<string, string> Values = new(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string, string?> Saved = new(StringComparer.OrdinalIgnoreCase);
        internal string? Deny;
        public string? Read(string extension) => Values.GetValueOrDefault(extension);
        public void Write(string extension, string? value)
        {
            if (extension == Deny) throw new UnauthorizedAccessException();
            if (value == null) Values.Remove(extension);
            else Values[extension] = value;
        }
        public bool Previous(string extension, out string? value) => Saved.TryGetValue(extension, out value);
        public void Remember(string extension, string? value) => Saved[extension] = value;
        public void Forget(string extension) => Saved.Remove(extension);
    }

    static void TestMediaClasses()
    {
        Console.WriteLine("Current process matches desktop user: " + MediaClassInstaller.InteractiveUser());
        var model = new TestClasses();
        model.Values[".mp3"] = "VLC.mp3";
        model.Values[".flac"] = "";
        model.Values[".mp4"] = "VLC.mp4";
        model.Values[".m3u8"] = "Previous.Playlist";
        model.Values[".txt"] = "Other.Text";
        Check(MediaClassInstaller.Apply(model,true) == 0 && model.Saved.Count == 71 &&
            MediaFiles.AudioExtensions.All(e=>model.Read(e)=="CloudCoreMediaPlayer.Audio") &&
            MediaFiles.VideoExtensions.All(e=>model.Read(e)=="CloudCoreMediaPlayer.Video") &&
            model.Read(".m3u8")=="Previous.Playlist" && model.Read(".txt")=="Other.Text",
            "install sets 71 audio/video Win32 classes without changing playlists or text");
        MediaClassInstaller.Apply(model,true);
        Check(model.Saved[".mp3"] == "VLC.mp3" && model.Saved[".flac"] == "" && model.Saved[".avi"] == null,
            "repeat install preserves previous, empty and absent class values");
        model.Values[".mp4"] = "NewPlayer.mp4";
        Check(MediaClassInstaller.Apply(model,false)==0 && model.Read(".mp3")=="VLC.mp3" &&
            model.Read(".flac")=="" && model.Read(".avi")==null && model.Read(".mp4")=="NewPlayer.mp4" &&
            model.Saved.Count==0 && model.Values.Count==5, "restore previous class without overwriting a later choice");
        model.Deny=".mp3";
        Check(MediaClassInstaller.Apply(model,true)==1 && model.Read(".mp3")=="VLC.mp3" &&
            model.Read(".mkv")=="CloudCoreMediaPlayer.Video", "locked extension does not block remaining media classes");
        Check(MediaClassInstaller.Apply(model,false)==0 && model.Saved.Count==0 && model.Values.Count==5,
            "uninstall after a partial media association install");
    }
}
