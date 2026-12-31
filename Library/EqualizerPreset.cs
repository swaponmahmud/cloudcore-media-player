using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CloudCoreMediaPlayer;

// The portable format intentionally excludes the output device, folders and media profile.
internal sealed record EqualizerPreset(string Format, bool Enabled, float[] Bands, float Preamp,
    int Bass=0,int Treble=0,int Balance=0,bool Night=false,bool Speech=false,int Surround=0,int VocalCut=0,int OrbitSeconds=0)
{
    internal const string Pro="CCPlayer-EQ31-v1", Classic="CCPlayer-EQ10-v1";
    private static readonly JsonSerializerOptions Options = new() {
        WriteIndented=true, MaxDepth=4, UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters=true
    };

    internal static EqualizerPreset Capture(SoundProfile s) =>
        new(Pro,s.Enabled,Array.ConvertAll(s.Bands,v=>(float)v),s.Preamp,s.Bass,s.Treble,s.Balance,
            s.Night,s.Speech,s.Surround,s.VocalCut,s.OrbitSeconds);

    private void Check(string expected)
    {
        if (Format!=expected || Format is not (Pro or Classic) || Bands==null ||
            Bands.Length!=(Format==Pro ? 31 : 10) || Bands.Any(v=>!float.IsFinite(v) || Math.Abs(v)>12) ||
            !float.IsFinite(Preamp) || Preamp is < -18 or > 12 ||
            (Format==Classic && Preamp < -12) ||
            (Format==Pro && (Preamp>6 || Preamp!=MathF.Round(Preamp) || Bands.Any(v=>v!=MathF.Round(v)))) ||
            Bass is < -12 or >12 || Treble is < -12 or >12 || Balance is < -100 or >100 ||
            Surround is < 0 or >100 || VocalCut is < 0 or >100 || OrbitSeconds is not (0 or >=4 and <=30))
            throw new InvalidDataException("Preset type or values do not match this equalizer.");
    }

    internal static EqualizerPreset Read(string file,string expected)
    {
        using var input=File.OpenRead(file);
        if(input.Length is <2 or >16384) throw new InvalidDataException("Invalid preset size.");
        var result=JsonSerializer.Deserialize<EqualizerPreset>(input,Options) ?? throw new InvalidDataException("Empty preset.");
        result.Check(expected);
        return result;
    }

    internal void Write(string file)
    {
        Check(Format);
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(this,Options));
            File.Move(tmp,file,true);
        }
        finally { File.Delete(tmp); }
    }
}
