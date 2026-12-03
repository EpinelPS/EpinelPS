using EpinelPS.Data;
using EpinelPS.Database;
using EpinelPS.Utils;

namespace EpinelPS.LobbyServer.Event;

[GameRequest("/event/login/allreceive")]
public class EventLoginReceiveAll : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        // ReqObtainLoginEventReward Fields: EventId, Day
        ReqObtainAllLoginEventReward req = await ReadData<ReqObtainAllLoginEventReward>();
        User user = GetUser();

        if (req.EventId == ComebackEvent.Id)
        {
            var claim = ComebackEvent.Claim(user);
            await WriteDataAsync(new ResObtainAllLoginEventReward { Reward = claim.Reward, Day = claim.LastDay });
            return;
        }

        ResObtainAllLoginEventReward response = new();

        if (!user.LoginEventInfo.TryGetValue(req.EventId, out var loginEventData))
        {
            loginEventData = new LoginEventData();
            user.LoginEventInfo.Add(req.EventId, loginEventData);
        }
        response.Reward = new();
        NetRewardData rewardData = new();
        GameData.Instance.LoginEventTable.Values.Where(ev => ev.EventId == req.EventId).ToList().ForEach(ev =>
        {
            if (!loginEventData.Days.Contains(ev.Day))
            {
                loginEventData.Days.Add(ev.Day);
                RewardRecord reward = GameData.Instance.GetRewardTableEntry(ev.RewardId) ?? throw new Exception($"unknown reward Id {ev.RewardId}");
                foreach (var item in reward.Rewards)
                {
                    if (item.RewardType != RewardType.None)
                    {
                        RewardUtils.AddSingleObject(user, ref rewardData, item.RewardId, item.RewardType, item.RewardValue);
                    }
                }
            }
        });

        response.Reward = rewardData;
        JsonDb.Save();
        await WriteDataAsync(response);
    }
}