using System;
using UnityEngine;

[DisallowMultipleComponent]
public class RunTimer : MonoBehaviour
{
    public bool IsRunning { get; private set; }
    public bool HasStarted { get; private set; }
    public bool HasFinishedRun { get; private set; }
    public double LastFinishedSeconds { get; private set; }
    public double ElapsedSeconds => IsRunning ? Math.Max(0d, Time.timeAsDouble - startedAt) : stoppedAt;
    private double startedAt, stoppedAt;
    private bool hasBeenInsideSpawn;

    // The scene manager calls this after movement and after water-contact handling.
    public void ObserveSpawn(bool inside)
    {
        if (HasStarted) return;
        if (inside) hasBeenInsideSpawn = true;
        else if (hasBeenInsideSpawn)
        {
            startedAt = Time.timeAsDouble;
            stoppedAt = 0d;
            HasStarted = IsRunning = true;
        }
    }
    public void ResetTimer()
    {
        IsRunning = HasStarted = hasBeenInsideSpawn = false;
        stoppedAt = startedAt = 0d;
    }
    // Fired with the finish time whenever a run is completed (used by the leaderboard).
    public static event Action<double> RunFinished;

    public void RecordFinish()
    {
        LastFinishedSeconds = ElapsedSeconds;
        HasFinishedRun = true;
        ResetTimer();
        RunFinished?.Invoke(LastFinishedSeconds);
    }
    public static string Format(double seconds)
    {
        long hundredths = (long)Math.Floor(Math.Max(0d, seconds) * 100d);
        return (hundredths / 6000).ToString("00") + ":" + ((hundredths / 100) % 60).ToString("00") +
               "." + (hundredths % 100).ToString("00");
    }
}
