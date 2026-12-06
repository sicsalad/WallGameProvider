namespace WallGames.Core.Events
{
    public enum AppEventType
    {
        None = 0,
        AppStarted = 1,
        ConfigChanged = 2,
        MatchFound = 3,
        MatchLost = 4,
        ReferenceSaved = 5,
        SnailEmotionChanged = 100,
        SnailMove = 101,
        SnailTurn = 102,
        SnailCrawlToggle = 103
    }
}