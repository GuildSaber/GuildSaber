using System;
using System.Runtime.CompilerServices;
using GuildSaber.Mod.Features.GuildSaber;
using GuildSaber.Mod.Features.GuildSaber.Runtime;
using UnityEngine;
using Zenject;

namespace GuildSaber.Mod.Features.PlayerCard.UI.Components;

public class PlayerCardPlayTime(GuildSaberConfig config)
    : IInitializable, ITickable
{
    public const int UpdateIntervalSec = 1;
    private readonly PlayerCardSessionXp _sessionXp = new();

    private float _addedTime;
    private float _lastTime;

    internal PlayerCardXpChange XpChange => _sessionXp.Displayed;
    public TimeOnlyLite Current => TimeOnlyLite.FromSeconds(_lastTime);

    public event Action<TimeOnlyLite>? OnTimeUpdate;
    internal event Action? OnSessionReset;

    public readonly record struct TimeOnlyLite(int Hours, int Minutes, int Seconds)
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static TimeOnlyLite FromSeconds(float seconds)
        {
            var hours = (int)(seconds / 3600);
            var minutes = (int)(seconds / 60) - hours * 60;
            seconds = seconds - hours * 3600 - minutes * 60;

            return new TimeOnlyLite(hours, minutes, (int)seconds);
        }
    }

    public void Initialize()
    {
        var currentTime = DateTime.Now;
        var savedTime = config.PlayerCard.TimerConfig;

        var day = GetDay(currentTime);
        // Older configs only stored the day of the month.
        if (savedTime.Day != day && savedTime.Day != currentTime.Day)
        {
            savedTime.PlayDurationSec = 0;
            savedTime.SessionXp = [];
        }

        savedTime.Day = day;
        _lastTime = savedTime.PlayDurationSec;
        _addedTime = _lastTime - Time.realtimeSinceStartup;
        _sessionXp.Restore(savedTime.SessionXp);
    }

    public void Tick()
    {
        var time = Time.realtimeSinceStartup + _addedTime;
        if (time - _lastTime < UpdateIntervalSec) return;

        if (config.PlayerCard.TimerConfig.Day != GetDay(DateTime.Now))
        {
            Reset();
            return;
        }

        _lastTime = time;
        config.PlayerCard.TimerConfig.PlayDurationSec = (int)time;
        OnTimeUpdate?.Invoke(Current);
    }

    private static int GetDay(DateTime date) => date.Year * 10000 + date.Month * 100 + date.Day;

    internal void Observe(GuildSaberSnapshot snapshot)
    {
        if (config.PlayerCard.TimerConfig.Day != GetDay(DateTime.Now)) Reset();

        if (config.Server is not { } server) return;
        _sessionXp.Observe(server, snapshot);
        config.PlayerCard.TimerConfig.SessionXp = _sessionXp.Save();
    }

    public void Reset()
    {
        (_addedTime, _lastTime) = (-Time.realtimeSinceStartup, 0f);
        config.PlayerCard.TimerConfig.Day = GetDay(DateTime.Now);
        config.PlayerCard.TimerConfig.PlayDurationSec = 0;
        config.PlayerCard.TimerConfig.SessionXp = [];
        _sessionXp.Reset();
        OnTimeUpdate?.Invoke(Current);
        OnSessionReset?.Invoke();
    }
}