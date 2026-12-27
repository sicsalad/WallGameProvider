namespace EasyWall.Lidar;

/// <summary>Parancsparaméterek kulcsai. Az értékek szövegek; a vezérlő ellenőrzi és típusra alakítja azokat.</summary>
public enum LidarCommandArgument
{
    /// <summary>COM-port neve (például COM3).</summary>
    PortName,
    /// <summary>Elvárt fizikai sorozatszám; csatlakozáskor ellenőrizhető.</summary>
    SerialNumber,
    /// <summary>Normal vagy Force, a StartScan parancshoz.</summary>
    ScanMode
}
