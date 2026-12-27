namespace EasyWall.Lidar;

/// <summary>Hardver nélkül is ellenőrizhető A1 standard ötbájtos csomagdekóder.</summary>
internal static class LidarPacketDecoder
{
    /// <summary>Szinkronbitek és szögtartomány ellenőrzése, Q6 szög és Q2 távolság dekódolása.
    /// A minőség és a fordulatjel nyers értékét megőrzi; nincs találatszűrés.</summary>
    public static bool TryDecode(ReadOnlySpan<byte> b, out LidarPoint point)
    {
        point = default;
        if (b.Length != 5) return false;
        bool start = (b[0] & 1) != 0;
        bool invertedStart = (b[0] & 2) != 0;
        if (start == invertedStart || (b[1] & 1) == 0) return false;
        float angle = ((b[1] >> 1) | (b[2] << 7)) / 64f;
        if (angle >= 360f) return false;
        point = new LidarPoint(angle, (b[3] | (b[4] << 8)) / 4f, (byte)(b[0] >> 2),
            start, DateTimeOffset.UtcNow);
        return true;
    }
}
