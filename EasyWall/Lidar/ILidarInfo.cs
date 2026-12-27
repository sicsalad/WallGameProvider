namespace EasyWall.Lidar;

/// <summary>A fizikai LiDAR azonosítóadatai és utoljára lekért egészségi állapota.</summary>
public interface ILidarInfo
{
    /// <summary>A Windowsban felismert eszköz megnevezése.</summary>
    string Name { get; }
    /// <summary>A készülék egyedi, hexadecimális sorozatszáma.</summary>
    string SerialNumber { get; }
    /// <summary>A soros kommunikáció COM-portja.</summary>
    string PortName { get; }
    /// <summary>A protokollban megadott numerikus modellazonosító.</summary>
    byte ModelId { get; }
    /// <summary>A firmware fő- és alverziója.</summary>
    string Firmware { get; }
    /// <summary>A hardververzió.</summary>
    byte HardwareVersion { get; }
    /// <summary>Az utolsó állapotlekérdezés; felderítés után még lehet null.</summary>
    LidarHealth? Health { get; }
}
