using EpinelPS.LobbyServer.Event;

namespace EpinelPS.LobbyServer.Pass;

[GameRequest("/pass/event/freereward/getactive")]
public class GetActiveFreeRewardData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetActiveFreeRewardPassData>();
        await WriteDataAsync(ComebackEvent.GetFreeRewardPassData(GetUser(), DateTimeOffset.UtcNow));
    }
}
