namespace CloudCoreMediaPlayer;

// Headphone and two-speaker processing. Delays are measured in stereo frames at 48 kHz.
internal sealed class SpatialProcessor
{
    private const int Rate = StereoProcessor.Rate;
    private readonly double _width, _cut, _step;
    private readonly double[] _room, _left, _right;
    private int _i, _ear;
    private double _low, _high, _lShadow, _rShadow, _phase, _roomLow;
    private static readonly double Bass = 1 - Math.Exp(-2*Math.PI*135/Rate);
    private static readonly double Presence = 1 - Math.Exp(-2*Math.PI*9200/Rate);

    internal SpatialProcessor(SoundProfile s)
    {
        _width=s.Surround/100d;
        _cut=s.VocalCut/100d;
        _step=s.OrbitSeconds==0 ? 0 : 2*Math.PI/(Rate*s.OrbitSeconds);
        _room=_width>0 ? new double[2048] : [];
        _left=_step>0 ? new double[64] : [];
        _right=_step>0 ? new double[64] : [];
    }

    internal void Clear()
    {
        _i=_ear=0;
        _low=_high=_lShadow=_rShadow=_phase=_roomLow=0;
        Array.Clear(_room);
        Array.Clear(_left);
        Array.Clear(_right);
    }

    private double Delay(double[] channel,double samples)
    {
        int whole=(int)samples;
        double fraction=samples-whole;
        int n=(_ear-whole)&63;
        return channel[n]*(1-fraction)+channel[(n-1)&63]*fraction;
    }

    internal void Process(ref double l,ref double r)
    {
        if (_cut>0)
        {
            // Subtract the shared midrange. Preserve bass, high air and the stereo side signal.
            double mid=(l+r)*.5;
            _low+=Bass*(mid-_low);
            _high+=Presence*(mid-_high);
            double center=(_high-_low)*_cut;
            l-=center;
            r-=center;
        }
        if (_width>0)
        {
            // Decorrelated early reflections, with a damped return from the rear channel.
            double side=(l-r)*.5;
            double early=_room[(_i-613)&2047]-.66*_room[(_i-929)&2047];
            _roomLow+=.35*(_room[(_i-1451)&2047]-_roomLow);
            _room[_i]=side+.18*(l+r)+.26*_roomLow;
            _i=(_i+1)&2047;
            double wide=_width*(.33*side+.29*early);
            double scale=1/(1+.12*_width);
            l=(l+wide+.12*_roomLow*_width)*scale;
            r=(r-wide+.12*_roomLow*_width)*scale;
        }
        if (_step==0) return;
        // A continuous orbit varies ear delay, level, and high-frequency shadow at the far ear.
        (double pan,double front)=Math.SinCos(_phase);
        _phase+=_step;
        if (_phase>=2*Math.PI) _phase-=2*Math.PI;
        double rear=(1-front)*.5;
        double mix=.14+.15*rear;
        _left[_ear]=l*(1-mix)+r*mix;
        _right[_ear]=r*(1-mix)+l*mix;
        double farL=Math.Max(0,pan), farR=Math.Max(0,-pan);
        l=Delay(_left,farL*29);
        r=Delay(_right,farR*29);
        _ear=(_ear+1)&63;
        _lShadow+=.33*(l-_lShadow);
        _rShadow+=.33*(r-_rShadow);
        l=(l+(_lShadow-l)*(.48*farL+.22*rear))*Math.Sqrt(.63-.46*pan);
        r=(r+(_rShadow-r)*(.48*farR+.22*rear))*Math.Sqrt(.63+.46*pan);
    }
}
