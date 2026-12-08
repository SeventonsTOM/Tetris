using System.Diagnostics;
using System.Text.Json;
using Tetris.Core;

const int count = 50_000;
var random = new Random(42);
var game = new GameSession(42); game.Start();
double[] times = new double[count];
int restarts = 0;
for (int i = -2000; i < count; i++)
{
    long start = Stopwatch.GetTimestamp();
    game.Apply((GameCommand)random.Next(0, 6));
    game.Advance(TimeSpan.FromMilliseconds(16));
    var state = game.Snapshot();
    if (state.Status == GameStatus.GameOver) { game = new GameSession(i); game.Start(); restarts++; }
    if (i >= 0) times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
}
Array.Sort(times);
Console.WriteLine(JsonSerializer.Serialize(new
{
    measuredAt = DateTimeOffset.Now,
    framework = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
    os = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
    build = "Release", seed = 42, samples = count, warmup = 2000,
    meanMicroseconds = times.Average(), p95Microseconds = times[(int)(count * .95)],
    maxMicroseconds = times[^1], restarts,
    scope = "Apply + Advance(16ms) + Snapshot; includes restart; excludes UI and disk IO"
}, new JsonSerializerOptions { WriteIndented = true }));
