namespace EasyWall.Lidar;

/// <summary>A kézi kalibráció szerkesztési tranzakciója. Az élő előnézet a valódi láncszem
/// ellenőrzött másolata; egy hibás módosítás vagy Cancel nem ronthatja el az eredeti modellt.</summary>
internal sealed class LidarCalibrationEditSession : IDisposable
{
    private readonly LidarPointFilterPipeline _pipeline;
    private readonly LidarCalibrationFilter _original;
    private LidarCalibrationFilter _current;
    private bool _finished;

    public LidarCalibrationEditSession(LidarPointFilterPipeline pipeline,LidarCalibrationFilter original)
    {
        _pipeline=pipeline;
        _original=_current=original;
    }

    public void Preview(LidarCalibrationFilter draft) => Replace(draft,true);

    public void Commit(LidarCalibrationFilter draft)
    {
        Replace(draft,false);
        _finished=true;
    }

    private void Replace(LidarCalibrationFilter draft,bool preview)
    {
        if (_finished) throw new InvalidOperationException("A kalibráció szerkesztése már befejeződött.");
        var next=(LidarCalibrationFilter)draft.Snapshot();
        next.Validate();
        // Csak az előnézetnél mutatjuk biztosan a vásznat, a végleges mentés a felhasználó
        // eredeti láthatósági beállítását őrzi meg.
        if (preview) next.ShowSonarPoints=true;
        if (!_pipeline.ReplaceFilter(_current,next))
            throw new InvalidOperationException("A kalibrációs szűrőlánc időközben megváltozott.");
        _current=next;
    }

    public void Dispose()
    {
        if (_finished) return;
        _finished=true;
        if (!ReferenceEquals(_current,_original))
            _pipeline.ReplaceFilter(_current,_original);
    }
}
