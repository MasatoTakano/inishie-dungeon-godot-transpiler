namespace As3Transpiler.Runtime;

// フレームの段（Godot での起動の設計 §4.1「1 フレームの中の順」）。Ruffle f442d833 core/src/frame_lifecycle.rs の AVM2 の段。
public enum FramePhase
{
    Idle,
    Enter,
    Construct,
    FrameScripts,
    Exit,
}

public static class FrameLifecycle
{
    // 1 フレームの 4 つの段（frame_lifecycle.rs:73-114 run_all_phases_avm2）。Host が、Idle の段（入力のイベントと非同期の完了）の後に
    // 呼ぶ。Enter: stage の子を前から（core/src/display_object/stage.rs:855-861）タイムラインを進めてから、enterFrame を broadcast する。
    // Construct: 置いた子の構築（文書クラスは最初のフレームのここで構築する）。FrameScripts: フレームのスクリプト。Exit: exitFrame の
    // broadcast（原作にリスナーが無いので配らない。DisplayObject へ足すと部分の印: Events.cs）。
    // 表示リストの外の MovieClip（Ruffle の orphan。:81-97）のタイムラインは進めない（原作の表示リストの外の MovieClip は、1 フレームの物だけ）。
    public static void RunAllPhases(FlashEnvironment environment)
    {
        var stage = environment.Stage;
        try
        {
            environment.Phase = FramePhase.Enter;
            foreach (var child in stage.__as3_children.ToArray()) child.EnterFrame();
            BroadcastEnterFrame(environment);
            environment.Phase = FramePhase.Construct;
            stage.ConstructFrame();
            environment.Phase = FramePhase.FrameScripts;
            stage.RunFrameScripts();
            environment.Phase = FramePhase.Exit;
        }
        finally
        {
            environment.Phase = FramePhase.Idle;
        }
    }

    // goto の中の段（frame_lifecycle.rs:124-174 run_inner_goto_frame。SWF 10 以上）: stage の全体で Construct・FrameScripts・Exit を回し、
    // 前の段へ戻す。enterFrame は配らない。
    internal static void RunInnerGotoFrame(FlashEnvironment environment)
    {
        var stage = environment.Stage;
        var old = environment.Phase;
        try
        {
            environment.Phase = FramePhase.Construct;
            stage.ConstructFrame();
            environment.Phase = FramePhase.FrameScripts;
            stage.RunFrameScripts();
            environment.Phase = FramePhase.Exit;
        }
        finally
        {
            environment.Phase = old;
        }
    }

    // enterFrame の broadcast（core/src/avm2.rs:412-455・core/src/avm2/events.rs:501-513）: 一覧（最初に足した順）のうち、配り始めの数だけ、
    // AT_TARGET で配る。1 つの Event を使い回す。
    internal static void BroadcastEnterFrame(FlashEnvironment environment)
    {
        var list = environment.EnterFrameBroadcast;
        int count = list.Count;
        var enterFrame = new Event(Event.ENTER_FRAME);
        for (int i = 0; i < count; i++) list[i].DispatchAtTarget(enterFrame);
    }
}
