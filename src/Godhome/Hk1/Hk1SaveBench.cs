using HutongGames.PlayMaker;

namespace Godhome;

/// <summary>
/// [Godhome] 前作大厅长椅的“存档”（0.10.8，PR #2）。前作长椅的 Bench Control 在 Save Game 状态里给 GameManager 发无参的
/// SaveGame 消息，丝之歌的 SaveGame 要一个参数，调不成（Unity 报 Failed to call function SaveGame），坐了也不存档。
/// Hk1Lobby.FixFsm 把那个 SendMessage 换成这个动作：
/// - 记下坐的是哪个房间的长椅（GodhomeSaveData.HubBenchScene），下次读档直接落在这张长椅上；
/// - 游戏存档里的复活点照旧写回织忆圣所的长椅（GodhomeSave.SetLobbyCheckpoint），再存一次档。
/// 只认大厅三个房间里的那张存档椅，而且人在大厅状态、没有战斗快照；温泉里的长椅只歇脚（PantheonRestBench）。
/// </summary>
internal sealed class Hk1SaveBench : FsmStateAction
{
    public override void OnEnter()
    {
        GameManager gm = GameManager.UnsafeInstance;
        string room = Owner.scene.name;
        // 只登记三个大厅里的存档椅，连战温泉里的长椅只供休息。
        if (GodhomeSave.IsGodhome(gm) && Hk1Lobby.HasHubBench(room) && Owner.name == Hk1Lobby.BenchMarker(room)
            && !SaveGuard.Active && ModeController.Instance?.State == LoomState.Lobby)
        {
            GodhomePlugin.Instance.Records.HubBenchScene = room;
            GodhomeSave.SetLobbyCheckpoint(gm.playerData);
            ModeController.Instance.SaveNow($"大厅长椅 / hub bench {room}@{Owner.name}");
        }
        Finish();
    }
}
