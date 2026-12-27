namespace EasyWall.Lidar;

/// <summary>A logikai üzemmód. A tanulás és kalibrálás későbbi bővítésre fenntartott értékek.</summary>
public enum LidarOperatingMode
{
    /// <summary>Pihenés, nincs aktív normál szkennelés.</summary>
    Idle,
    /// <summary>Normál adatfeldolgozási üzem, Normal vagy Force scan mellett.</summary>
    Normal,
    /// <summary>Későbbi háttértanításhoz fenntartva.</summary>
    Learning,
    /// <summary>Későbbi koordinátakalibrációhoz fenntartva.</summary>
    Calibration
}
