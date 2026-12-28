namespace EasyWall.Lidar;

/// <summary>Egyszerű, csak olvasó predikátum; a mérőszálon fut. Átalakításhoz az ILidarPointFilter használható.</summary>
public delegate bool LidarPointFilter(LidarPoint point);
