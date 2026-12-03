using EpinelPS.Data;
using EpinelPS.Database;
using EpinelPS.Utils;

namespace EpinelPS.LobbyServer.Event;

internal static class ComebackEvent
{
    internal const int Id = 90007; // ComeBackUserEvent2 in the supported static data.
    internal const int DurationDays = 14;

    internal static bool IsAvailable => GameData.Instance is { } data &&
        data.eventManagers.TryGetValue(Id, out var record) && record.EventSystemType == EventSystemType.ComeBackUserEvent2;

    internal static DateTimeOffset? GetStartUtc(User user)
    {
        lock (user)
            return user.ComebackEventStartUtc;
    }

    internal static bool SetEnabled(User user, bool enabled)
    {
        lock (user)
        {
            if (enabled && !IsAvailable)
                return false;

            var now = DateTimeOffset.UtcNow;
            var previousStart = user.ComebackEventStartUtc;
            if (enabled ? previousStart is { } start && start.AddDays(DurationDays) > now : previousStart is null)
                return true;

            // Keep claimed rewards when stopping or starting another window.
            user.ComebackEventStartUtc = enabled ? now : null;
            try
            {
                JsonDb.Save();
            }
            catch
            {
                user.ComebackEventStartUtc = previousStart;
                throw;
            }
            return true;
        }
    }

    private static (DateTimeOffset Start, DateTimeOffset End)? GetWindow(User user, DateTimeOffset now)
    {
        if (!IsAvailable || GetStartUtc(user) is not { } start)
            return null;

        var end = start.AddDays(DurationDays);
        return now >= start && now < end ? (start, end) : null;
    }

    internal static NetEventWithJoinData? GetJoinedEvent(User user)
    {
        var window = GetWindow(user, DateTimeOffset.UtcNow);
        if (window is not { } active)
            return null;

        return new NetEventWithJoinData
        {
            JoinAt = active.Start.UtcTicks,
            EventData = new NetEventData
            {
                Id = Id,
                EventSystemType = (int)EventSystemType.ComeBackUserEvent2,
                EventStartDate = active.Start.UtcTicks,
                EventVisibleDate = active.Start.UtcTicks,
                EventEndDate = active.End.UtcTicks,
                EventDisableDate = active.End.UtcTicks,
            },
        };
    }

    internal static ResGetActiveFreeRewardPassData GetFreeRewardPassData(User user, DateTimeOffset now)
    {
        ResGetActiveFreeRewardPassData response = new();
        if (GetWindow(user, now) is null)
            return response;

        // The lobby evaluates the return-event badge against this pass before opening Home.
        var data = GameData.Instance;
        foreach (var pass in data.FreeRewardPassManagerTable.Values.Where(pass => pass.EventId == Id))
        {
            NetFreeRewardPassInfo info = new() { FreeRewardPassManagerTableId = pass.Id };
            foreach (var rank in data.FreeRewardPassTable.Values.Where(rank => rank.PassId == pass.Id).OrderBy(rank => rank.PassRank))
                info.FreeRewardPassRankList.Add(new NetFreeRewardPassRankData { FreeRewardPassRank = rank.PassRank });

            foreach (var mission in data.FreeRewardPassMissionTable.Values.Where(mission => mission.MissionGroupId == pass.MissionGroupId).OrderBy(mission => mission.Order))
                info.FreeRewardPassMissionConditionList.Add(new NetFreeRewardPassMissionCondition { FreeRewardPassMissionTableId = mission.Id });

            response.FreeRewardPassList.Add(info);
        }
        return response;
    }

    private static (int Day, long Date) GetAttendance(DateTimeOffset start, DateTimeOffset now)
    {
        int resetHour = JsonDb.Instance.ResetHourUtcTime;
        var startDay = start.UtcDateTime.AddHours(-resetHour).Date;
        var currentDay = now.UtcDateTime.AddHours(-resetHour).Date;
        var currentReset = currentDay.AddHours(resetHour);
        return (Math.Min(DurationDays, (currentDay - startDay).Days + 1), Math.Max(start.UtcTicks, currentReset.Ticks));
    }

    private static IEnumerable<LoginEventRecord> RewardDays => GameData.Instance.LoginEventTable.Values
        .Where(record => record.EventId == Id).OrderBy(record => record.Day);

    internal static ResLoginEventData GetLoginData(User user)
    {
        ResLoginEventData response = new() { LastAttendance = new() };
        lock (user)
        {
            var now = DateTimeOffset.UtcNow;
            if (GetWindow(user, now) is not { } active)
                return response;

            response.EndDate = active.End.UtcTicks;
            response.DisableDate = active.End.UtcTicks;
            (response.LastAttendance.Day, response.LastAttendance.AttendanceDate) = GetAttendance(active.Start, now);
            user.LoginEventInfo.TryGetValue(Id, out var state);
            foreach (var record in RewardDays)
                response.RewardHistories.Add(new LoginEventRewardHistory { Day = record.Day, IsReceived = state?.Days.Contains(record.Day) == true });
        }
        return response;
    }

    internal static (NetRewardData Reward, int LastDay) Claim(User user, int? requestedDay = null)
    {
        NetRewardData reward = new();
        int lastDay = 0;
        lock (user)
        {
            var now = DateTimeOffset.UtcNow;
            if (GetWindow(user, now) is not { } active)
                return (reward, lastDay);

            var attendance = GetAttendance(active.Start, now);
            var state = user.LoginEventInfo.GetValueOrDefault(Id) ?? new LoginEventData();
            foreach (var record in RewardDays)
            {
                if (record.Day < 1 || record.Day > attendance.Day ||
                    (requestedDay.HasValue && record.Day != requestedDay.Value) || state.Days.Contains(record.Day))
                    continue;

                reward.MergeFrom(RewardUtils.RegisterRewardsForUser(user, record.RewardId));
                state.Days.Add(record.Day);
                lastDay = record.Day;
            }

            if (lastDay > 0)
            {
                state.LastDay = attendance.Day;
                state.LastDate = attendance.Date;
                user.LoginEventInfo[Id] = state;
                JsonDb.Save();
            }
        }
        return (reward, lastDay);
    }
}
