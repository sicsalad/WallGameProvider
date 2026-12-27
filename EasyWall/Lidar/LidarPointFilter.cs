namespace EasyWall.Lidar;

/// <summary>Egy pontszűrő. Igaz esetén a pont továbbjut a következő szűrőhöz,
/// hamis esetén a pont kiesik. A szűrő a mérőszálon fut; gyors és nem blokkoló legyen.</summary>
/// <param name="point">A nyers mérés és számított fizikai X/Y koordinátái.</param>
public delegate bool LidarPointFilter(LidarPointXYEventArgs point);
