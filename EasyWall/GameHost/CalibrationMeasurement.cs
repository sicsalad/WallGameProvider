namespace EasyWall.GameHost;

/// <summary>Egy fizikai poláris mintaközéppont és a hozzá tartozó vászonpixel (valamint a mintaszám).</summary>
public sealed record CalibrationMeasurement(int Number, double ScreenX, double ScreenY, float Angle, float Distance, int Samples);

public readonly record struct CalibrationBoundaryRect(int X,int Y,int Width,int Height);

/// <summary>Four physical corners from the ordered perimeter trace and visible canvas rectangle.</summary>
public sealed record CalibrationBoundary(CalibrationMeasurement[] Corners, CalibrationBoundaryRect VisibleLocal)
{
    internal static (double X,double Y) XY(CalibrationMeasurement p)
    {
        var rad=p.Angle*Math.PI/180;
        return (p.Distance*Math.Cos(rad),p.Distance*Math.Sin(rad));
    }
    public static CalibrationBoundary? TryCreate(IReadOnlyList<CalibrationMeasurement> trace,CalibrationBoundaryRect visible)
    {
        if(trace.Count!=9 || trace.Any(p=>p.Distance<=0||!float.IsFinite(p.Distance)||!float.IsFinite(p.Angle))) return null;
        var xy=trace.Select(XY).ToArray();
        double sign=0,minSide=double.PositiveInfinity;
        for(int i=0;i<4;i++)
        {
            var a=xy[2*i]; var m=xy[2*i+1]; var b=xy[(2*i+2)%8]; var c=xy[(2*i+4)%8];
            double ux=b.X-a.X,uy=b.Y-a.Y,vx=c.X-b.X,vy=c.Y-b.Y;
            double size=Math.Sqrt(ux*ux+uy*uy), next=Math.Sqrt(vx*vx+vy*vy);
            if(size<120||next<120) return null;
            minSide=Math.Min(minSide,size);
            double cross=ux*vy-uy*vx;
            if(Math.Abs(cross)<size*next*.15 || (i>0&&Math.Sign(cross)!=sign)) return null;
            sign=Math.Sign(cross);
            double fraction=((m.X-a.X)*ux+(m.Y-a.Y)*uy)/(size*size);
            double off=Math.Abs((m.X-a.X)*uy-(m.Y-a.Y)*ux)/size;
            if(fraction<.15||fraction>.85||off>Math.Max(80,size*.12)) return null;
        }
        var end=xy[8]; var start=xy[0];
        if(Math.Sqrt(Math.Pow(end.X-start.X,2)+Math.Pow(end.Y-start.Y,2))>Math.Max(100,minSide*.08)) return null;
        var corners=new[]{trace[0],trace[2],trace[4],trace[6]}.Select((p,i)=>p with{Number=i+1}).ToArray();
        return ProjectionCalibration.TryCreate(corners) is not null ? new CalibrationBoundary(corners,visible) : null;
    }
}

