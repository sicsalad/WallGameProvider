namespace EasyWall.Lidar;

/// <summary>Minimum: a legközelebbi minta; Median: legalább három mintából a felső medián; LowerPercentile: alsó 10%-os percentilis.</summary>
public enum LidarThresholdLearningMode { Minimum, Median, LowerPercentile }
