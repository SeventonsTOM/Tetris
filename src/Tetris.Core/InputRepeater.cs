namespace Tetris.Core;

/// <summary>不依赖系统键盘自动重复。左右同时按住时相互抵消。</summary>
public sealed class InputRepeater(Action<GameCommand> send)
{
    private readonly HashSet<GameCommand> held = [];
    private double horizontalTime;
    private double downTime;
    private int previousDirection;
    private bool repeating;

    public bool Press(GameCommand command)
    {
        if (!held.Add(command)) return false;
        if (command is GameCommand.Left or GameCommand.Right) UpdateHorizontalDirection();
        else send(command);
        return true;
    }

    public void Release(GameCommand command)
    {
        if (!held.Remove(command)) return;
        if (command is GameCommand.Left or GameCommand.Right) UpdateHorizontalDirection();
        if (command == GameCommand.SoftDrop) downTime = 0;
    }

    public void Clear()
    {
        held.Clear(); horizontalTime = downTime = 0; previousDirection = 0; repeating = false;
    }

    private void UpdateHorizontalDirection()
    {
        int direction = (held.Contains(GameCommand.Right) ? 1 : 0) - (held.Contains(GameCommand.Left) ? 1 : 0);
        if (direction == previousDirection) return;
        previousDirection = direction;
        horizontalTime = 0;
        repeating = false;
        if (direction != 0) send(direction < 0 ? GameCommand.Left : GameCommand.Right);
    }

    public void Advance(double elapsedMs)
    {
        if (!double.IsFinite(elapsedMs) || elapsedMs <= 0) return;
        elapsedMs = Math.Min(50, elapsedMs);
        if (previousDirection != 0)
        {
            horizontalTime += elapsedMs;
            double interval = repeating ? 55 : 160;
            if (horizontalTime >= interval)
            {
                horizontalTime -= interval; repeating = true;
                send(previousDirection < 0 ? GameCommand.Left : GameCommand.Right);
            }
        }
        if (held.Contains(GameCommand.SoftDrop))
        {
            downTime += elapsedMs;
            if (downTime >= 45) { downTime %= 45; send(GameCommand.SoftDrop); }
        }
    }
}
