namespace EasyWall.GameHost;

/// <summary>Egy fizikai poláris mintaközéppont és a hozzá tartozó vászonpixel (valamint a mintaszám).</summary>
public sealed record CalibrationMeasurement(int Number, double ScreenX, double ScreenY, float Angle, float Distance, int Samples);

public readonly record struct CalibrationBoundaryRect(int X,int Y,int Width,int Height);

/// <summary>Loose affine estimate from all nine labelled touches. The exact mapping is
/// intentionally left to the subsequent five-point calibration.</summary>
public sealed record CalibrationBoundary(CalibrationMeasurement[] Corners, CalibrationBoundaryRect VisibleLocal)
{
    public CalibrationMeasurement[] Trace { get; init; } = [];
    internal static (double X,double Y) XY(CalibrationMeasurement p)
    {
        var rad=p.Angle*Math.PI/180;
        return (p.Distance*Math.Cos(rad),p.Distance*Math.Sin(rad));
    }
    public static CalibrationBoundary? TryCreate(IReadOnlyList<CalibrationMeasurement> trace,CalibrationBoundaryRect visible)
    {
        if(trace.Count!=9 || visible.Width<=0 || visible.Height<=0 ||
            trace.Any(p=>p.Distance<=0||!float.IsFinite(p.Distance)||!float.IsFinite(p.Angle)||
                !double.IsFinite(p.ScreenX)||!double.IsFinite(p.ScreenY))) return null;
        // Fit raw physical coordinates as a function of normalized screen coordinates.
        // Midpoints and the return to the start are additional observations, not strict tests.
        var samples=trace.Select(p=>
        {
            var xy=XY(p);
            return (U:(p.ScreenX-visible.X)/visible.Width,V:(p.ScreenY-visible.Y)/visible.Height,xy.X,xy.Y);
        }).ToArray();
        double mu=samples.Average(p=>p.U),mv=samples.Average(p=>p.V);
        double mx=samples.Average(p=>p.X),my=samples.Average(p=>p.Y);
        double uu=0,vv=0,uv=0,ux=0,vx=0,uy=0,vy=0;
        foreach(var p in samples)
        {
            double u=p.U-mu,v=p.V-mv,x=p.X-mx,y=p.Y-my;
            uu+=u*u; vv+=v*v; uv+=u*v; ux+=u*x; vx+=v*x; uy+=u*y; vy+=v*y;
        }
        double det=uu*vv-uv*uv;
        if(!double.IsFinite(det)||det<=1e-10) return null;
        double rx=(ux*vv-vx*uv)/det,ry=(uy*vv-vy*uv)/det;
        double dx=(vx*uu-ux*uv)/det,dy=(vy*uu-uy*uv)/det;
        double length=Math.Sqrt((rx*rx+ry*ry)*(dx*dx+dy*dy));
        double cross=rx*dy-ry*dx;
        // Only a genuinely indeterminate pair of axes fails after all 9 have been accepted.
        if(!double.IsFinite(length)||length<1||Math.Abs(cross)<length*.1) return null;
        var corners=new[]{(U:0d,V:0d),(U:1d,V:0d),(U:1d,V:1d),(U:0d,V:1d)}.Select((p,i)=>
        {
            double x=mx+rx*(p.U-mu)+dx*(p.V-mv),y=my+ry*(p.U-mu)+dy*(p.V-mv);
            return new CalibrationMeasurement(i+1,visible.X+p.U*visible.Width,visible.Y+p.V*visible.Height,
                (float)((Math.Atan2(y,x)*180/Math.PI+360)%360),(float)Math.Sqrt(x*x+y*y),1);
        }).ToArray();
        return new CalibrationBoundary(corners,visible){Trace=trace.ToArray()};
    }
}
