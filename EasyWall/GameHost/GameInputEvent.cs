namespace EasyWall.GameHost;
public enum GameInputAction { Hit, PointerDown, PointerMove, PointerUp }
public readonly record struct GameInputEvent(
    GameInputAction Action, long PointerId, double X, double Y,
    DateTimeOffset Timestamp, string Source)
{
    public object ToWebMessage() => new
    {
        type = "easywall-input",
        action = Action switch
        {
            GameInputAction.Hit => "hit",
            GameInputAction.PointerDown => "pointerDown",
            GameInputAction.PointerMove => "pointerMove",
            _ => "pointerUp"
        },
        pointerId = PointerId,
        x = X, y = Y,
        timestamp = Timestamp.ToUnixTimeMilliseconds(),
        source = Source
    };
}
public interface IGameInputSink
{
    Task SendAsync(GameInputEvent input);
}
