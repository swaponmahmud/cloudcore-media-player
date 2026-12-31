using System.Windows.Controls;

namespace CloudCoreMediaPlayer;

internal sealed record DeckState
{
    public string Title { get; init; } = "CC Player";
    public System.Windows.Media.ImageSource? Artwork { get; init; }
    public string Next { get; init; } = "";
    public string Elapsed { get; init; } = "00:00";
    public string Duration { get; init; } = "00:00";
    public string Status { get; init; } = "";
    public string Format { get; init; } = "";
    public string Rate { get; init; } = "-- kHz";
    public string Bitrate { get; init; } = "-- Kbps";
    public double Progress { get; init; }
    public double Volume { get; init; } = .75;
    public bool Playing { get; init; }
    public bool Muted { get; init; }
    public bool Active { get; init; }
    public bool Shuffle { get; init; }
    public bool EqEnabled { get; init; } = true;
    public int Repeat { get; init; }
    public int Index { get; init; } = -1;
    public string[] Items { get; init; } = [];
    public float[] Bands { get; init; } = new float[10];
    public float Preamp { get; init; }

    internal static Canvas Create(string id, Action<string, double> send) => id switch
    {
        "winamp" => new WinampDeck(send),
        "ultra" => new PowerDeck(send),
        "jukebox" => new JukeboxDeck(send),
        "jet" or "aimp" or "nokia" or "walkman" or "sony" => new FreshDeck(id, send),
        _ => throw new ArgumentException("Unknown audio skin", nameof(id))
    };
    internal void Draw(Canvas control)
    {
        switch (control)
        {
            case WinampDeck w: w.Update(this); break;
            case PowerDeck p: p.Update(this); break;
            case JukeboxDeck j: j.Update(this); break;
            case FreshDeck f: f.Update(this); break;
        }
    }
}
