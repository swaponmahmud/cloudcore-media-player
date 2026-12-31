namespace CloudCoreMediaPlayer;

internal sealed class SoundProfile
{
    internal static readonly double[] Centers = [20,25,31.5,40,50,63,80,100,125,160,200,250,315,400,500,630,800,
        1000,1250,1600,2000,2500,3150,4000,5000,6300,8000,10000,12500,16000,20000];
    public bool Enabled { get; set; }
    public bool Night { get; set; }
    public bool Speech { get; set; }
    public int Surround { get; set; }
    public int VocalCut { get; set; }
    public int OrbitSeconds { get; set; }
    public int Bass { get; set; }
    public int Treble { get; set; }
    public int Balance { get; set; }
    public int Preamp { get; set; }
    public int[] Bands { get; set; } = new int[31];
    public string Output { get; set; } = "";

    internal bool NeedsOutput => Enabled || Output.Length > 0;

    internal void Validate()
    {
        if (Bands?.Length != Centers.Length) Bands = new int[Centers.Length];
        for (int i = 0; i < Bands.Length; i++) Bands[i] = Math.Clamp(Bands[i], -12, 12);
        Surround = Math.Clamp(Surround,0,100);
        VocalCut = Math.Clamp(VocalCut,0,100);
        OrbitSeconds = OrbitSeconds==0 ? 0 : Math.Clamp(OrbitSeconds,4,30);
        Bass = Math.Clamp(Bass, -12, 12);
        Treble = Math.Clamp(Treble, -12, 12);
        Preamp = Math.Clamp(Preamp, -18, 6);
        Balance = Math.Clamp(Balance, -100, 100);
        if (Output == null || Output.Length > 96 || Output.Any(char.IsControl)) Output = "";
    }
}

// Stereo direct-form II transposed biquads. The state of each channel is independent.
internal sealed class StereoProcessor
{
    internal const int Rate = 48000;
    private struct Section
    {
        private readonly double _b0, _b1, _b2, _a1, _a2;
        private double _l1, _l2, _r1, _r2;

        internal Section(double hz, double db, double q = 4.318, int shelf = 0)
        {
            double w = 2 * Math.PI * hz / Rate, a = Math.Pow(10, db / 40);
            double cosine = Math.Cos(w), alpha = Math.Sin(w) / (2 * q);
            if (shelf == 0)
            {
                double d = 1 + alpha / a;
                _b0 = (1 + alpha * a) / d;
                _b1 = _a1 = -2 * cosine / d;
                _b2 = (1 - alpha * a) / d;
                _a2 = (1 - alpha / a) / d;
            }
            else
            {
                double p = a + 1, m = a - 1, t = Math.Sqrt(2 * a) * Math.Sin(w);
                double d = p - shelf * m * cosine + t;
                _b0 = a * (p + shelf * m * cosine + t) / d;
                _b1 = -2 * a * (shelf * m + p * cosine) / d;
                _b2 = a * (p + shelf * m * cosine - t) / d;
                _a1 = 2 * (shelf * m - p * cosine) / d;
                _a2 = (p - shelf * m * cosine - t) / d;
            }
        }

        internal void Process(ref double left, ref double right)
        {
            double l = left * _b0 + _l1, r = right * _b0 + _r1;
            _l1 = left * _b1 - l * _a1 + _l2;
            _l2 = left * _b2 - l * _a2;
            _r1 = right * _b1 - r * _a1 + _r2;
            _r2 = right * _b2 - r * _a2;
            left = l;
            right = r;
        }

        internal void Clear() => _l1 = _l2 = _r1 = _r2 = 0;
    }

    private readonly Section[] _sections;
    private readonly bool _night;
    private readonly SpatialProcessor? _space;
    private readonly double _left, _right;
    private double _envelope;

    internal StereoProcessor(SoundProfile settings)
    {
        var s = settings.Enabled ? settings : new SoundProfile();
        var sections = new List<Section>();
        for (int i = 0; i < s.Bands.Length; i++)
            if (s.Bands[i] != 0) sections.Add(new(SoundProfile.Centers[i], s.Bands[i]));
        if (s.Bass != 0) sections.Add(new(110, s.Bass, shelf:-1));
        if (s.Treble != 0) sections.Add(new(6000, s.Treble, shelf:1));
        if (s.Speech) { sections.Add(new(2200, 4.5, .85)); sections.Add(new(150, -3, shelf:-1)); }
        _sections = [..sections];
        _night = s.Night;
        if (s.Surround>0 || s.VocalCut>0 || s.OrbitSeconds>0) _space=new SpatialProcessor(s);
        double gain = Math.Pow(10, s.Preamp / 20d);
        _left = gain * Math.Min(1, (100 - s.Balance) / 100d);
        _right = gain * Math.Min(1, (100 + s.Balance) / 100d);
    }

    internal void Clear()
    {
        _envelope = 0;
        _space?.Clear();
        foreach (ref var section in _sections.AsSpan()) section.Clear();
    }

    internal void Render(Span<short> samples, int volume)
    {
        double level = volume / 100d;
        for (int i = 0; i < samples.Length; i += 2)
        {
            double l = samples[i], r = samples[i + 1];
            foreach (ref var section in _sections.AsSpan()) section.Process(ref l, ref r);
            _space?.Process(ref l,ref r);
            double scale = level;
            if (_night)
            {
                // Linked peak detector, fast attack and a smooth ~180 ms release.
                _envelope = Math.Max(Math.Max(Math.Abs(l), Math.Abs(r)), _envelope * .9998843);
                scale *= 1.4 / Math.Pow(Math.Max(1, _envelope / 5200), .75);
            }
            samples[i] = (short)Math.Clamp(Math.Round(l * scale * _left), short.MinValue, short.MaxValue);
            samples[i+1] = (short)Math.Clamp(Math.Round(r * scale * _right), short.MinValue, short.MaxValue);
        }
    }
}
