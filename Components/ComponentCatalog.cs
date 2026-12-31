using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CloudCoreMediaPlayer;

internal sealed record ComponentSpec(string Id, string Name, string Version, long Size, string Sha256,
    string Url, string[] Required, string[] Optional)
{
    internal string Entry => Required[0];
    internal bool Archive => Url.EndsWith(".zip", StringComparison.Ordinal);
    internal IEnumerable<string> Files => Required.Concat(Optional);
    internal string Repository => Id == "ffmpeg" ? "GyanD/codexffmpeg" : "ggml-org/whisper.cpp";
    internal string Tag => Id == "ffmpeg" ? Version : "v" + Version;

    internal ComponentSpec WithPin(string version, long size, string sha256)
    {
        if (Id is not ("ffmpeg" or "whisper") || !ComponentCatalog.ValidVersion(version)
            || !ComponentCatalog.ValidDigest(sha256) || size is < 1 or > 350_000_000)
            throw new InvalidDataException("Invalid component pin.");
        var tag = Id == "ffmpeg" ? version : "v" + version;
        var asset = Id == "ffmpeg" ? $"ffmpeg-{version}-essentials_build.zip" : "whisper-bin-x64.zip";
        return this with
        {
            Version = version, Size = size, Sha256 = sha256,
            Url = $"https://github.com/{Repository}/releases/download/{tag}/{asset}"
        };
    }
}

internal static class ComponentCatalog
{
    internal const string Feed = "https://raw.githubusercontent.com/swaponmahmud/cloudcore-media-player/main/Components/catalog.json";
    internal static readonly ComponentSpec[] Defaults =
    [
        new ComponentSpec("ffmpeg", "FFmpeg", "", 0, "", "", ["ffmpeg.exe", "ffprobe.exe"], [])
            .WithPin("8.0.1", 106259850, "e2aaeaa0fdbc397d4794828086424d4aaa2102cef1fb6874f6ffd29c0b88b673"),
        new ComponentSpec("whisper", "Whisper CLI", "", 0, "", "",
            ["whisper-cli.exe", "whisper.dll", "ggml.dll", "ggml-base.dll", "ggml-cpu.dll"],
            ["SDL2.dll", "libomp140.x86_64.dll"])
            .WithPin("1.8.2", 3832432, "b1514ebc099765e39fa37eb780b92a140a94c86bb0b3b3d98226b38825979732"),
        new("tiny", "Whisper Tiny · multilingual", "1.0", 77691713,
            "be07e048e1e599ad46341c8d2a135645097a538221678b7acdd1b1919c6e1b21",
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-tiny.bin", ["ggml-tiny.bin"], []),
        new("noise", "RNNoise · speech cleanup", "1.0", 302903,
            "6b8943dc4a9b6b24425873992a44f29c0577503276456af46a8854774faeb294",
            "https://raw.githubusercontent.com/richardpl/arnndn-models/0fda24c46d78f0207d820bb970fbe85c1971b39c/std.rnnn",
            ["std.rnnn"], []),
        new("upscale", "Real-ESRGAN · 2× Vulkan", "0.2.5.0", 45474481,
            "abc02804e17982a3be33675e4d471e91ea374e65b70167abc09e31acb412802d",
            "https://github.com/xinntao/Real-ESRGAN/releases/download/v0.2.5.0/realesrgan-ncnn-vulkan-20220424-windows.zip",
            ["realesrgan-ncnn-vulkan.exe", "vcomp140.dll", "models/realesr-animevideov3-x2.param",
                "models/realesr-animevideov3-x2.bin"], [])
    ];

    internal static bool ValidDigest(string? digest) => digest is { Length: 64 } && digest.All(char.IsAsciiHexDigit);
    internal static bool ValidVersion(string? version) => version is { Length: < 32 } &&
        Regex.IsMatch(version, @"\A[0-9]{1,5}(?:\.[0-9]{1,5}){1,3}\z") && Version.TryParse(version, out _);
    internal static bool Newer(string version, string current) => Version.Parse(version) > Version.Parse(current);

    // A remote catalog can approve new version numbers and hashes. It cannot choose URLs or output paths.
    internal static ComponentSpec[] ReadPins(JsonElement feed)
    {
        var tools = feed.GetProperty("tools");
        if (feed.GetProperty("schema").GetInt32() != 1 || tools.GetArrayLength() != 2)
            throw new InvalidDataException("Unsupported component catalog.");
        var result = (ComponentSpec[])Defaults.Clone();
        var seen = new HashSet<string>();
        foreach (var pin in tools.EnumerateArray())
        {
            string id = pin.GetProperty("id").GetString() ?? "";
            if (!seen.Add(id) || id is not ("ffmpeg" or "whisper"))
                throw new InvalidDataException("Unknown or duplicate component.");
            int i = Array.FindIndex(Defaults, s => s.Id == id);
            var item = Defaults[i].WithPin(pin.GetProperty("version").GetString() ?? "",
                pin.GetProperty("size").GetInt64(), pin.GetProperty("sha256").GetString() ?? "");
            if (Newer(item.Version, Defaults[i].Version)) result[i] = item;
            else if (item.Version == Defaults[i].Version &&
                (item.Sha256 != Defaults[i].Sha256 || item.Size != Defaults[i].Size))
                throw new InvalidDataException("Catalog attempted to change a pinned release.");
        }
        return result;
    }

    internal static void VerifyUpstream(ComponentSpec item, JsonElement release)
    {
        var assets = release.GetProperty("assets").EnumerateArray()
            .Where(a => a.GetProperty("browser_download_url").GetString() == item.Url).ToArray();
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean() ||
            release.GetProperty("tag_name").GetString() != item.Tag || assets.Length != 1 ||
            assets[0].GetProperty("state").GetString() != "uploaded" ||
            assets[0].GetProperty("size").GetInt64() != item.Size ||
            !string.Equals(assets[0].GetProperty("digest").GetString(), "sha256:" + item.Sha256,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The upstream release does not match the CC Player catalog.");
    }
}
