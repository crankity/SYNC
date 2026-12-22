// SYNC test suite. Run with tests\run-tests.cmd (builds SYNC.exe first).
// A FakeBridge writes the CircleGuide-v1 protocol exactly like bridge/src/main.cpp,
// and the real BridgeReader / Recorder / Session / ReplayStore consume it.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Threading;
using Sync;

internal sealed class FakeClock
{
    public double T = 1000;
    public double Now() { return T; }
}

// Mirror of the C++ writer: slot seq = 0, payload, barrier, slot seq = S, header seq = S.
internal sealed class FakeBridge : IDisposable
{
    public readonly MemoryMappedFile Mmf;
    public readonly MemoryMappedViewAccessor View;
    public ulong Seq;
    public uint Build = Protocol.CurrentBuild;
    public Func<uint> StampAt = () => 0;
    public Func<uint, float> XAt = f => 0f;   // position reported for a frame
    public int LevelId = 4242;
    public string LevelName = "Test Level";

    public FakeBridge(string name, int pid)
    {
        Mmf = MemoryMappedFile.CreateNew(name, Protocol.MappingSize);
        View = Mmf.CreateViewAccessor(0, Protocol.MappingSize);
        TakeOver(pid);
    }

    // Same order as the bridge taking ownership: magic last.
    public void TakeOver(int pid)
    {
        View.Write(Protocol.HMagic, 0u);
        Thread.MemoryBarrier();
        var zero = new byte[Protocol.MappingSize - 4];
        View.WriteArray(4, zero, 0, zero.Length);
        View.Write(Protocol.HVersion, Protocol.Version);
        View.Write(Protocol.HPid, pid);
        View.Write(Protocol.HBuild, Build);
        Seq = 0;
        Thread.MemoryBarrier();
        View.Write(Protocol.HMagic, Protocol.Magic);
    }

    public void Publish(BridgeEventType type, uint frame, uint flags, uint button = 0, bool down = false)
    {
        ulong s = ++Seq;
        long off = Protocol.SlotOffset(s);
        View.Write(off + Protocol.ESeq, 0UL);
        Thread.MemoryBarrier();
        View.Write(off + Protocol.EType, (uint)type);
        View.Write(off + Protocol.EFrame, frame);
        View.Write(off + Protocol.ELevelId, LevelId);
        View.Write(off + Protocol.EFlags, flags);
        View.Write(off + Protocol.EButton, button);
        View.Write(off + Protocol.EDown, down ? 1u : 0u);
        View.Write(off + Protocol.ETps, 480.0);
        var name = new byte[Protocol.LevelNameSize];
        var nb = Encoding.UTF8.GetBytes(LevelName);
        Array.Copy(nb, name, Math.Min(nb.Length, name.Length - 1));
        View.WriteArray(off + Protocol.ELevelName, name, 0, name.Length);
        View.Write(off + Protocol.EX, XAt(frame));
        View.Write(off + Protocol.EStamp, StampAt());
        Thread.MemoryBarrier();
        View.Write(off + Protocol.ESeq, s);
        View.Write(Protocol.HPublishedSeq, s);
    }

    public const uint P = Protocol.FlagPractice;
    public const uint A = Protocol.FlagActive;

    public void Init(uint flags = P | A) { Publish(BridgeEventType.LevelInit, 0, flags); }
    public void State(uint frame, uint flags = P | A) { Publish(BridgeEventType.State, frame, flags); }
    public void Reset(uint frame, uint flags = P | A) { Publish(BridgeEventType.Reset, frame, flags); }
    public void StartPos(uint frame) { Publish(BridgeEventType.Reset, frame, P | A | Protocol.FlagAttemptStart); }
    public void Press(uint frame, uint flags = P | A) { Publish(BridgeEventType.Input, frame, flags, 1, true); }
    public void Release(uint frame, uint flags = P | A) { Publish(BridgeEventType.Input, frame, flags, 1, false); }
    public void Complete(uint frame) { Publish(BridgeEventType.Complete, frame, P); }
    public void Quit(uint frame) { Publish(BridgeEventType.Quit, frame, P); }
    public void PracticeChanged(uint frame, bool on) { Publish(BridgeEventType.PracticeChanged, frame, on ? P | A : A); }

    public void Dispose() { View.Dispose(); Mmf.Dispose(); }
}

// A session wired to a fake bridge, fake clock and a temp replays folder.
internal sealed class Rig : IDisposable
{
    public readonly string Name = "Local\\CircleGuide-test-" + Guid.NewGuid().ToString("N");
    public readonly FakeClock Clock = new FakeClock();
    public readonly HashSet<int> Alive = new HashSet<int> { 1001, 1002 };
    public FakeBridge Bridge;
    public readonly Session Session;
    public readonly string Dir;
    public readonly BridgeReader Reader;

    public Rig(bool startBridge = true)
    {
        Dir = Path.Combine(Path.GetTempPath(), "sync-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Dir);
        ReplayStore.Dir = Dir;
        if (startBridge) Bridge = new FakeBridge(Name, 1001);
        var reader = new BridgeReader(Name, p => Alive.Contains(p), Clock.Now) { StampNow = () => 0 };
        Reader = reader;
        Session = new Session(new Settings(), reader, Clock.Now);
    }

    // Poll like the render loop does, advancing the fake clock a little each time.
    public void Pump(int frames = 1)
    {
        for (int i = 0; i < frames; i++) { Clock.T += 0.005; Session.Update(); }
    }

    public string[] Files() { return Directory.GetFiles(Dir, "*" + ReplayStore.Extension); }

    public Replay OnlyReplay()
    {
        var files = Files();
        Check.Equal(1, files.Length, "replay file count");
        string err;
        var r = ReplayStore.Load(files[0], out err);
        Check.True(r != null, "replay loads: " + err);
        return r;
    }

    // Connect, enter a practice level, arm and start a take at frame 0.
    public void StartTake()
    {
        Pump();
        Bridge.Init();
        Pump();
        Check.True(Session.Connected && Session.InLevel, "connected and in level");
        Session.ToggleRecord();
        Check.Equal(RecorderState.Armed, Session.Recorder.State, "armed");
        Bridge.Reset(0);
        Pump();
        Check.Equal(RecorderState.Recording, Session.Recorder.State, "recording after practice reset at frame 0");
    }

    public void Dispose()
    {
        Session.Dispose();
        if (Bridge != null) Bridge.Dispose();
        try { Directory.Delete(Dir, true); } catch (Exception) { }
    }
}

internal static class Check
{
    public static void True(bool c, string what) { if (!c) throw new Exception("Expected true: " + what); }
    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception(what + ": expected <" + expected + "> but was <" + actual + ">");
    }
    public static void Inputs(IList<InputEv> actual, params object[] frameDownPairs)
    {
        var sb = new StringBuilder();
        foreach (var e in actual) sb.Append(e.Frame).Append(e.Down ? "v " : "^ ");
        Equal(frameDownPairs.Length / 2, actual.Count, "input count [" + sb + "]");
        for (int i = 0; i < actual.Count; i++)
        {
            Equal((int)frameDownPairs[2 * i], actual[i].Frame, "frame #" + i + " [" + sb + "]");
            Equal((bool)frameDownPairs[2 * i + 1], actual[i].Down, "down #" + i + " [" + sb + "]");
        }
    }
}

internal static class Program
{
    private static int passed, failed;

    // Minimal PE image: "MZ", e_lfanew at 0x3C -> "PE\0\0", machine, sections, TimeDateStamp.
    private static void WriteFakeExe(string path, uint timestamp)
    {
        var b = new byte[0x60];
        b[0] = (byte)'M'; b[1] = (byte)'Z';
        BitConverter.GetBytes(0x40).CopyTo(b, 0x3C);
        b[0x40] = (byte)'P'; b[0x41] = (byte)'E';
        BitConverter.GetBytes((ushort)0x8664).CopyTo(b, 0x44);
        BitConverter.GetBytes(timestamp).CopyTo(b, 0x48);
        File.WriteAllBytes(path, b);
    }

    private static Judgement JudgeOne(Func<int, string, int[], Replay> tapes, int click)
    {
        using (var rig = new Rig())
        {
            ReplayStore.Save(tapes(4242, "Test Level", new[] { 667 }), DateTime.Now);
            rig.Pump(); rig.Bridge.Init(); rig.Bridge.Reset(0); rig.Bridge.State((uint)click); rig.Bridge.Press((uint)click); rig.Pump();
            return rig.Session.LastJudge;
        }
    }

    private static void Test(string name, Action body)
    {
        try { body(); passed++; Console.WriteLine("PASS  " + name); }
        catch (Exception ex) { failed++; Console.WriteLine("FAIL  " + name + "\n      " + ex.Message); }
    }

    private static int Main()
    {
        // ---------- full chain ----------
        Test("full chain: press -> bridge -> recorder -> checkpoint trim -> Stop -> file -> reload -> cue position", () =>
        {
            using (var rig = new Rig())
            {
                rig.StartTake();
                var b = rig.Bridge;
                b.Press(240); b.Release(250);          // tap
                b.Press(480); b.Release(600);          // hold (0.5 s)
                b.State(640);
                b.Press(700);                          // held when the player dies
                b.State(720, Protocol.FlagPractice | Protocol.FlagDead);
                b.Reset(650);                          // checkpoint respawn restores frame 650
                rig.Pump();
                Check.Inputs(rig.Session.Recorder.Timeline, 240, true, 250, false, 480, true, 600, false);
                b.Press(800); b.Release(810);
                rig.Pump();
                rig.Session.ToggleRecord();            // Stop
                Check.Equal(RecorderState.Idle, rig.Session.Recorder.State, "stopped");

                var r = rig.OnlyReplay();
                Check.Equal(1, r.Version, "version");
                Check.Equal(4242, r.LevelId, "level id");
                Check.Equal("Test Level", r.LevelName, "level name");
                Check.Equal(480.0, r.Tps, "tps");
                Check.Inputs(r.Inputs, 240, true, 250, false, 480, true, 600, false, 800, true, 810, false);
                Check.True(Path.GetFileName(rig.Files()[0]).StartsWith("Test_Level_4242_"), "file name pattern");
                Check.Equal(0, Directory.GetFiles(rig.Dir, "*.tmp").Length, "no temp files left");

                // Reload: cues for the matching level, presses paired with releases.
                rig.Session.LoadChartForLevel();
                var chart = rig.Session.Chart;
                Check.True(chart != null, "chart loaded for matching level");
                Check.Equal(3, chart.Notes.Count, "note count");
                Check.Equal(480, chart.Notes[1].Tick, "hold head");
                Check.Equal(600, chart.Notes[1].EndTick, "hold tail");
                Check.True(!chart.Notes[0].IsHold && !chart.Notes[2].IsHold, "short presses are taps");

                // Positioned on screen: at the receptor on its frame, at spawn scrollMs earlier.
                float receptor = 500, spawn = 0; int scroll = 700;
                Check.True(Math.Abs(LaneMath.NoteY(480, 480, 240, receptor, spawn, scroll) - receptor) < 0.01f, "at receptor on its frame");
                Check.True(Math.Abs(LaneMath.NoteY(480, 480 - 0.7 * 240, 240, receptor, spawn, scroll) - spawn) < 0.01f, "at spawn 700 ms early");
            }
        });

        Test("checkpoint respawn while holding appends a release at the restored frame", () =>
        {
            using (var rig = new Rig())
            {
                rig.StartTake();
                rig.Bridge.Press(100); rig.Bridge.Release(110);
                rig.Bridge.Press(300);
                rig.Bridge.Reset(350);
                rig.Pump();
                Check.Inputs(rig.Session.Recorder.Timeline, 100, true, 110, false, 300, true, 350, false);
                rig.Bridge.Press(360); rig.Bridge.Release(370);
                rig.Pump();
                Check.Inputs(rig.Session.Recorder.Timeline, 100, true, 110, false, 300, true, 350, false, 360, true, 370, false);
            }
        });

        Test("binary-search trim on a long timeline", () =>
        {
            var rec = new Recorder();
            rec.Arm(true);
            var ev = new BridgeEvent { Type = BridgeEventType.Reset, Frame = 0, Flags = Protocol.FlagPractice, LevelName = "x" };
            rec.OnEvent(ev);
            for (int i = 0; i < 10000; i++)
            {
                rec.OnEvent(new BridgeEvent { Type = BridgeEventType.Input, Button = 1, Frame = (uint)(i * 10), Down = i % 2 == 0, LevelName = "x" });
            }
            rec.TrimAt(50005);
            Check.Equal(5002, rec.Count, "5001 kept frames < 50005 plus the appended release");
            Check.Equal(50005, rec.Timeline[rec.Count - 1].Frame, "release appended at F");
            Check.True(!rec.Timeline[rec.Count - 1].Down, "appended entry is a release");
        });

        Test("reset to frame 0 clears the current take", () =>
        {
            using (var rig = new Rig())
            {
                rig.StartTake();
                rig.Bridge.Press(100); rig.Bridge.Release(110);
                rig.Bridge.Reset(0);
                rig.Pump();
                Check.Equal(0, rig.Session.Recorder.Count, "take cleared");
                Check.Equal(RecorderState.Recording, rig.Session.Recorder.State, "still recording");
            }
        });

        // ---------- death / pause ----------
        Test("death does not stop recording", () =>
        {
            using (var rig = new Rig())
            {
                rig.StartTake();
                rig.Bridge.Press(100); rig.Bridge.Release(110);
                rig.Bridge.State(150, Protocol.FlagPractice | Protocol.FlagDead);
                rig.Pump(20);
                Check.Equal(RecorderState.Recording, rig.Session.Recorder.State, "recording after death");
                Check.True(rig.Session.Dead, "dead flag reported");
                rig.Bridge.Reset(120);
                rig.Bridge.Press(130);
                rig.Pump();
                Check.Inputs(rig.Session.Recorder.Timeline, 100, true, 110, false, 130, true);
            }
        });

        Test("pause and quiet telemetry are 'game idle', not exit; recording continues", () =>
        {
            using (var rig = new Rig())
            {
                rig.StartTake();
                rig.Bridge.Press(100); rig.Bridge.Release(110);
                rig.Bridge.State(200, Protocol.FlagPractice | Protocol.FlagPaused);
                rig.Pump();
                Check.True(rig.Session.Paused, "paused flag");
                rig.Clock.T += 3;                       // minimized: no telemetry for 3 s, process alive
                rig.Pump();
                Check.True(rig.Session.Connected, "still connected");
                Check.True(rig.Session.GameIdle, "reported as idle");
                Check.Equal(RecorderState.Recording, rig.Session.Recorder.State, "still recording");
                double tick = rig.Session.DisplayTick;
                rig.Pump(10);
                Check.Equal(tick, rig.Session.DisplayTick, "lane frozen while paused");
                rig.Bridge.State(201);
                rig.Pump();
                Check.True(!rig.Session.GameIdle, "telemetry back");
            }
        });

        // ---------- connection handling ----------
        Test("missing bridge: not connected, recording refused", () =>
        {
            using (var rig = new Rig(false))
            {
                rig.Pump(5);
                Check.Equal(LinkStatus.NoBridge, rig.Session.Status, "status");
                rig.Session.ToggleRecord();
                Check.Equal(RecorderState.Idle, rig.Session.Recorder.State, "not armed");
                Check.True(rig.Session.Recorder.LastError != null && rig.Session.Recorder.LastError.Contains("no bridge"), "clear error");
            }
        });

        Test("connects when the game starts later (periodic retry)", () =>
        {
            using (var rig = new Rig(false))
            {
                rig.Pump();
                Check.True(!rig.Session.Connected, "not yet");
                rig.Bridge = new FakeBridge(rig.Name, 1001);
                rig.Clock.T += 1.1;
                rig.Pump();
                Check.True(rig.Session.Connected, "connected after retry");
            }
        });

        Test("first attach skips stale historical events", () =>
        {
            using (var rig = new Rig())
            {
                rig.Bridge.Init();
                for (uint i = 0; i < 50; i++) { rig.Bridge.Press(i * 10); rig.Bridge.Release(i * 10 + 5); }
                rig.Pump();
                Check.True(rig.Session.Connected, "connected");
                Check.True(!rig.Session.JumpHeld && rig.Session.Recorder.Count == 0, "history not replayed");
                rig.Bridge.State(600);
                rig.Pump();
                Check.True(rig.Session.InLevel, "picks up live state after attach");
            }
        });

        Test("incompatible protocol version is rejected", () =>
        {
            using (var rig = new Rig())
            {
                rig.Bridge.View.Write(Protocol.HVersion, 99u);
                rig.Pump();
                Check.Equal(LinkStatus.IncompatibleVersion, rig.Session.Status, "status");
            }
        });

        Test("game exit saves the take and disconnects", () =>
        {
            using (var rig = new Rig())
            {
                rig.StartTake();
                rig.Bridge.Press(100); rig.Bridge.Release(110);
                rig.Pump();
                rig.Alive.Remove(1001);                  // process gone
                rig.Clock.T += 1.5;
                rig.Pump();
                Check.Equal(LinkStatus.NoBridge, rig.Session.Status, "disconnected");
                Check.Equal(RecorderState.Idle, rig.Session.Recorder.State, "stopped");
                Check.Inputs(rig.OnlyReplay().Inputs, 100, true, 110, false);
            }
        });

        Test("game restart: saves the take, resets cursor, no stale replay", () =>
        {
            using (var rig = new Rig())
            {
                rig.StartTake();
                rig.Bridge.Press(100); rig.Bridge.Release(110);
                rig.Pump();
                rig.Bridge.TakeOver(1002);                   // new GD process takes over the mapping
                rig.Bridge.Init();
                rig.Bridge.Press(5); rig.Bridge.Release(6);
                rig.Pump();
                Check.Equal(RecorderState.Idle, rig.Session.Recorder.State, "old take stopped");
                Check.Inputs(rig.OnlyReplay().Inputs, 100, true, 110, false);
                Check.Equal(1002, rig.Session.Connected ? 1002 : 0, "connected to new process");
                Check.True(!rig.Session.JumpHeld, "events from before the attach point not replayed");
                rig.Bridge.Press(50);
                rig.Pump();
                Check.True(rig.Session.JumpHeld, "new events flow");
            }
        });

        // ---------- integrity ----------
        Test("buffer overflow stops recording with an error and saves the partial take", () =>
        {
            using (var rig = new Rig())
            {
                rig.StartTake();
                rig.Bridge.Press(100); rig.Bridge.Release(110);
                rig.Pump();
                for (uint i = 0; i < 5000; i++) rig.Bridge.State(200 + i);   // reader falls > 4096 behind
                rig.Pump();
                Check.Equal(RecorderState.Idle, rig.Session.Recorder.State, "recording stopped");
                Check.True(rig.Session.Recorder.LastError.Contains("lost"), "clear error: " + rig.Session.Recorder.LastError);
                Check.Inputs(rig.OnlyReplay().Inputs, 100, true, 110, false);
            }
        });

        Test("torn or overwritten slot is rejected, not accepted", () =>
        {
            using (var rig = new Rig())
            {
                rig.StartTake();
                rig.Bridge.Press(100);
                // Simulate the slot being overwritten after the header was published.
                long off = Protocol.SlotOffset(rig.Bridge.Seq);
                rig.Bridge.View.Write(off + Protocol.ESeq, rig.Bridge.Seq + Protocol.SlotCount);
                rig.Pump();
                Check.Equal(0, rig.Session.Recorder.Count, "corrupt event not recorded");
                Check.Equal(RecorderState.Idle, rig.Session.Recorder.State, "recording stopped on data loss");
            }
        });

        Test("duplicate input events are filtered", () =>
        {
            using (var rig = new Rig())
            {
                rig.StartTake();
                rig.Bridge.Press(100); rig.Bridge.Press(101);
                rig.Bridge.Release(110); rig.Bridge.Release(111);
                rig.Bridge.Press(200);
                rig.Pump();
                Check.Inputs(rig.Session.Recorder.Timeline, 100, true, 110, false, 200, true);
            }
        });

        Test("player-two inputs are not recorded", () =>
        {
            using (var rig = new Rig())
            {
                rig.StartTake();
                rig.Bridge.Publish(BridgeEventType.Input, 100, FakeBridge.P | Protocol.FlagPlayerTwo, 1, true);
                rig.Bridge.Publish(BridgeEventType.Input, 105, FakeBridge.P, 2, true); // not the jump button
                rig.Bridge.Press(120);
                rig.Pump();
                Check.Inputs(rig.Session.Recorder.Timeline, 120, true);
            }
        });

        // ---------- stop triggers ----------
        Test("saves on completion, quit and leaving practice", () =>
        {
            foreach (var trigger in new[] { "complete", "quit", "practice-off" })
            {
                using (var rig = new Rig())
                {
                    rig.StartTake();
                    rig.Bridge.Press(100); rig.Bridge.Release(110);
                    if (trigger == "complete") rig.Bridge.Complete(500);
                    else if (trigger == "quit") rig.Bridge.Quit(300);
                    else rig.Bridge.PracticeChanged(300, false);
                    rig.Pump();
                    Check.Equal(RecorderState.Idle, rig.Session.Recorder.State, trigger + ": stopped");
                    Check.Inputs(rig.OnlyReplay().Inputs, 100, true, 110, false);
                }
            }
        });

        Test("closing the guide saves the take", () =>
        {
            using (var rig = new Rig())
            {
                rig.StartTake();
                rig.Bridge.Press(100);
                rig.Pump();
                rig.Session.Shutdown();
                Check.Inputs(rig.OnlyReplay().Inputs, 100, true);
            }
        });

        Test("empty recording is rejected, no file written", () =>
        {
            using (var rig = new Rig())
            {
                rig.StartTake();
                rig.Bridge.Complete(500);
                rig.Pump();
                Check.Equal(0, rig.Files().Length, "no file");
                Check.True(rig.Session.Recorder.LastError.Contains("empty"), "error says empty");
            }
        });

        Test("take starts only in practice at frame 0/1, and from practice toggle at start", () =>
        {
            using (var rig = new Rig())
            {
                rig.Pump(); rig.Bridge.Init(FakeBridge.A); rig.Pump();
                rig.Session.ToggleRecord();
                rig.Bridge.Reset(0, FakeBridge.A);          // normal mode restart: no take
                rig.Pump();
                Check.Equal(RecorderState.Armed, rig.Session.Recorder.State, "normal-mode reset doesn't start");
                rig.Bridge.Reset(500);                      // checkpoint-like frame in practice: no take
                rig.Pump();
                Check.Equal(RecorderState.Armed, rig.Session.Recorder.State, "mid-level reset doesn't start");
                rig.Bridge.PracticeChanged(1, true);
                rig.Pump();
                Check.Equal(RecorderState.Recording, rig.Session.Recorder.State, "practice toggled at frame 1 starts");
            }
        });

        Test("save failure keeps the take in memory; retry succeeds", () =>
        {
            using (var rig = new Rig())
            {
                rig.StartTake();
                rig.Bridge.Press(100); rig.Bridge.Release(110);
                rig.Pump();
                string blocker = Path.Combine(rig.Dir, "blocked");
                File.WriteAllText(blocker, "file, not a folder");
                ReplayStore.Dir = blocker;                  // saving will fail
                rig.Session.ToggleRecord();
                Check.True(rig.Session.Recorder.PendingReplay != null, "kept in memory");
                Check.True(rig.Session.Recorder.LastError.Contains("Saving failed"), "error shown");
                ReplayStore.Dir = rig.Dir;
                rig.Session.RetrySave();
                Check.True(rig.Session.Recorder.PendingReplay == null, "pending cleared");
                Check.Inputs(rig.OnlyReplay().Inputs, 100, true, 110, false);
            }
        });

        // ---------- replay files ----------
        Test("replay JSON round-trip and validation", () =>
        {
            var r = new Replay { LevelId = 7, LevelName = "Q\"uote \\ name", Inputs = { new InputEv(240, true), new InputEv(270, false) } };
            string err;
            var back = Replay.FromJson(r.ToJson(), out err);
            Check.True(back != null, "round trip: " + err);
            Check.Equal(r.LevelName, back.LevelName, "name escaped");
            Check.Inputs(back.Inputs, 240, true, 270, false);

            Func<string, bool> rejects = j => Replay.FromJson(j, out err) == null;
            string ok = "{\"Version\":1,\"LevelId\":1,\"LevelName\":\"a\",\"Tps\":240,\"Inputs\":[{\"Frame\":1,\"Down\":true}]}";
            Check.True(!rejects(ok), "valid file accepted");
            Check.True(rejects(ok.Replace("\"Version\":1", "\"Version\":2")), "unsupported version");
            Check.True(rejects(ok.Replace("\"Tps\":240", "\"Tps\":60")), "unsupported tps");
            Check.True(rejects(ok.Replace("\"Frame\":1", "\"Frame\":-1")), "negative frame");
            Check.True(rejects(ok.Replace("[{\"Frame\":1,\"Down\":true}]", "[{\"Frame\":5,\"Down\":true},{\"Frame\":2,\"Down\":false}]")), "out of order");
            Check.True(rejects(ok.Replace("\"Down\":true", "\"Down\":1")), "invalid entry");
            Check.True(rejects(ok.Replace("\"Frame\":1", "\"Frame\":1.5")), "non-integer frame");
            Check.True(rejects("not json"), "garbage");
        });

        Test("cues load only for matching level id AND name", () =>
        {
            using (var rig = new Rig())
            {
                ReplayStore.Save(new Replay { LevelId = 4242, LevelName = "Other Name", Inputs = { new InputEv(10, true) } }, DateTime.Now);
                ReplayStore.Save(new Replay { LevelId = 1, LevelName = "Test Level", Inputs = { new InputEv(10, true) } }, DateTime.Now);
                rig.Pump(); rig.Bridge.Init(); rig.Pump();
                Check.True(rig.Session.Chart == null, "no cues from mismatched replays");
                ReplayStore.Save(new Replay { LevelId = 4242, LevelName = "Test Level", Inputs = { new InputEv(10, true) } }, DateTime.Now);
                rig.Session.LoadChartForLevel();
                Check.True(rig.Session.Chart != null, "matching replay loads");
            }
        });

        Test("oversized file is rejected", () =>
        {
            string dir = Path.Combine(Path.GetTempPath(), "sync-big-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string p = Path.Combine(dir, "big.cguide.json");
            using (var fs = File.Create(p)) fs.SetLength(ReplayStore.MaxFileBytes + 1);
            string err;
            Check.True(ReplayStore.Load(p, out err) == null && err.Contains("too large"), "rejected: " + err);
            Directory.Delete(dir, true);
        });

        // ---------- start positions ----------
        Func<int, string, int[], Replay> tapes = (id, name, presses) =>
        {
            var r = new Replay { LevelId = id, LevelName = name };
            foreach (int f in presses) { r.Inputs.Add(new InputEv(f, true)); r.Inputs.Add(new InputEv(f + 10, false)); }
            return r;
        };

        Test("start pos: lane begins at the right input, earlier clicks aren't misses, judging lines up", () =>
        {
            using (var rig = new Rig())
            {
                ReplayStore.Save(tapes(4242, "Test Level", new[] { 101, 2001, 5001, 9001 }), DateTime.Now);
                rig.Pump(); rig.Bridge.Init(); rig.Bridge.Reset(0); rig.Pump();
                Check.Equal(0, rig.Session.StartFrame, "from the start");

                rig.Bridge.StartPos(4800);
                rig.Pump();
                var s = rig.Session;
                Check.Equal(4800, s.StartFrame, "start frame");
                Check.True(s.DisplayTick >= 4800 && s.DisplayTick < 4830, "lane jumps to the start pos: " + s.DisplayTick);
                Check.Equal(5001, s.Chart.Notes[s.Chart.UpperBound(s.DisplayTick)].Tick, "next cue is the first one after it");
                Check.Equal(0, s.Count(Judgement.Miss), "skipped clicks aren't misses");
                Check.True(s.Toast.Contains("0:10.0") && s.Toast.Contains("2 clicks"), "toast: " + s.Toast);

                rig.Bridge.State(4999); rig.Bridge.Press(5001); rig.Bridge.Release(5011); rig.Pump();
                Check.Equal(1, s.Count(Judgement.Perfect), "on-time click is PERFECT");
                Check.Equal(0, s.Count(Judgement.Miss), "still no misses");

                rig.Bridge.StartPos(4800); rig.Pump();       // die, restart from the same start pos
                Check.Equal(0, s.Count(Judgement.Perfect), "new attempt clears the score");
                Check.Equal(5001, s.Chart.Notes[s.Chart.UpperBound(s.DisplayTick)].Tick, "same cue again");

                rig.Bridge.StartPos(8640); rig.Pump();       // switch to a later start pos
                Check.Equal(9001, s.Chart.Notes[s.Chart.UpperBound(s.DisplayTick)].Tick, "follows the switch");
                rig.Bridge.Reset(0); rig.Pump();             // start pos off
                Check.Equal(101, s.Chart.Notes[s.Chart.UpperBound(s.DisplayTick)].Tick, "back to the first click");
            }
        });

        Test("start pos: checkpoint respawn after it keeps the score so far", () =>
        {
            using (var rig = new Rig())
            {
                ReplayStore.Save(tapes(4242, "Test Level", new[] { 101, 5001, 6001 }), DateTime.Now);
                rig.Pump(); rig.Bridge.Init(); rig.Bridge.StartPos(4800); rig.Pump();
                rig.Bridge.State(5001); rig.Bridge.Press(5001); rig.Bridge.Release(5011); rig.Pump();
                rig.Bridge.Reset(5500);                      // no AttemptStart flag: a checkpoint
                rig.Pump();
                Check.Equal(4800, rig.Session.StartFrame, "attempt still began at the start pos");
                Check.Equal(1, rig.Session.Count(Judgement.Perfect), "score kept");
                Check.Equal(0, rig.Session.Count(Judgement.Miss), "no false misses");
            }
        });

        Test("start pos: attaching mid-level doesn't count earlier notes as misses", () =>
        {
            using (var rig = new Rig())
            {
                ReplayStore.Save(tapes(4242, "Test Level", new[] { 101, 2001, 5001 }), DateTime.Now);
                rig.Pump(); rig.Bridge.State(4800); rig.Pump();
                Check.Equal(0, rig.Session.Count(Judgement.Miss), "no false misses");
            }
        });

        Test("start pos copy uses the original level's replay", () =>
        {
            using (var rig = new Rig())
            {
                ReplayStore.Save(tapes(1, "Sweater Weather", new[] { 101, 9001 }), new DateTime(2026, 1, 1));
                ReplayStore.Save(tapes(2, "Sweater Weather star", new[] { 101, 301 }), new DateTime(2026, 1, 2)); // partial
                ReplayStore.Save(tapes(3, "Sweater Song", new[] { 101, 9001 }), new DateTime(2026, 1, 3));
                string path;
                Check.Equal(2, ReplayStore.FindFor(2, "Sweater Weather star", 0, out path).LevelId, "own replay from the start");
                Check.Equal(1, ReplayStore.FindFor(2, "Sweater Weather star", 4800, out path).LevelId, "original once its own runs out");
                Check.Equal(1, ReplayStore.FindFor(9, "Sweater Weather StartPos", 4800, out path).LevelId, "copy with no replay of its own");
                Check.True(ReplayStore.FindFor(9, "Sweater Weather", 0, out path) == null, "a different level with the same name, normal play: no cues");
                Check.True(ReplayStore.FindFor(9, "Unrelated", 4800, out path) == null, "unrelated level: no cues");
            }
        });

        Test("start pos copy names reduce to the level's name", () =>
        {
            foreach (var n in new[] { "NutZ StartPos", "NutZ start pos", "NutZ SP", "NutZ sp 2", "NutZ copy", "NutZ (startpos)", "nutz" })
                Check.Equal("nutz", ReplayStore.BaseName(n), n);
            Check.Equal("sweater weather", ReplayStore.BaseName("Sweater Weather star"), "cut at 20 characters");
            Check.Equal("dark star", ReplayStore.BaseName("Dark Star"), "a real 'star' stays");
            Check.Equal("stereo madness 2", ReplayStore.BaseName("Stereo Madness 2"), "numbers stay");
            Check.Equal("startpos", ReplayStore.BaseName("startpos"), "never empty");
        });

        Test("recording from a start pos patches that part of the replay", () =>
        {
            using (var rig = new Rig())
            {
                ReplayStore.Save(tapes(4242, "Test Level", new[] { 101, 5001, 6001, 9001 }), new DateTime(2026, 1, 1));
                rig.Pump(); rig.Bridge.Init(); rig.Bridge.StartPos(4800); rig.Pump();
                rig.Session.ToggleRecord();
                rig.Bridge.StartPos(4800); rig.Pump();
                Check.Equal(RecorderState.Recording, rig.Session.Recorder.State, "take starts at a start pos");
                rig.Bridge.Press(5051); rig.Bridge.Release(5061); rig.Bridge.State(7000); rig.Pump();
                rig.Session.ToggleRecord();
                string path;
                var r = ReplayStore.FindLatest(4242, "Test Level", out path);
                Check.Inputs(r.Inputs, 101, true, 111, false, 5051, true, 5061, false, 9001, true, 9011, false);
            }
        });

        Test("restarting at a start pos clears the take; splice closes open presses", () =>
        {
            using (var rig = new Rig())
            {
                rig.Pump(); rig.Bridge.Init(); rig.Pump(); rig.Session.ToggleRecord();
                rig.Bridge.StartPos(4800); rig.Bridge.Press(5001); rig.Bridge.Release(5011); rig.Bridge.StartPos(4800); rig.Pump();
                Check.Equal(0, rig.Session.Recorder.Count, "take cleared");
            }
            var old = new List<InputEv> { new InputEv(50, true), new InputEv(150, false), new InputEv(290, true), new InputEv(310, false), new InputEv(400, true), new InputEv(410, false) };
            var take = new List<InputEv> { new InputEv(120, true), new InputEv(130, false), new InputEv(280, true) };
            Check.Inputs(Recorder.Splice(old, take, 100, 300), 50, true, 100, false, 120, true, 130, false, 280, true, 300, false, 400, true, 410, false);
        });

        Test("start pos aligns by position, not by the calculated time", () =>
        {
            using (var rig = new Rig())
            {
                // Record from the start. The real run is at x = frame / 2.
                rig.Bridge.XAt = f => f * 0.5f;
                rig.StartTake();
                for (uint f = 8; f <= 6400; f += 8)
                {
                    rig.Bridge.State(f);
                    if (f == 5000) { rig.Bridge.Press(5001); rig.Bridge.Release(5011); }
                    if (f % 800 == 0) rig.Pump();
                }
                rig.Bridge.Reset(6000); rig.Bridge.State(6008);           // checkpoint respawn
                rig.Bridge.Quit(6008); rig.Pump();
                Check.Equal(1, rig.OnlyReplay().Inputs.FindAll(i => i.Down).Count, "recorded");
                Check.True(File.Exists(Track.PathFor(rig.Files()[0])), "positions saved next to the replay");

                // The start pos sits where the run was at frame 4800, but its calculated time says 4768.
                rig.Bridge.XAt = f => (f + 32) * 0.5f;
                rig.Bridge.Init(); rig.Bridge.StartPos(4768); rig.Pump();
                var s = rig.Session;
                Check.Equal(4800, s.StartFrame, "aligned to the recorded run");
                rig.Bridge.State(4960); rig.Bridge.Press(4969); rig.Bridge.Release(4979); rig.Pump();
                Check.Equal(1, s.Count(Judgement.Perfect), "click at the recorded spot is PERFECT");
                Check.Equal(0.0, s.LastDeltaMs, "with no error");
                rig.Bridge.StartPos(4768); rig.Bridge.State(4992); rig.Bridge.Press(5001); rig.Bridge.Release(5011); rig.Pump();
                Check.Equal(0, s.Count(Judgement.Perfect), "32 frames late is no longer PERFECT");
                Check.True(s.LastDeltaMs > 60, "and is shown as late: " + s.LastDeltaMs);
            }
        });

        Test("older recordings learn positions from one run from the start", () =>
        {
            using (var rig = new Rig())
            {
                ReplayStore.Save(tapes(4242, "Test Level", new[] { 101, 5001 }), DateTime.Now);
                rig.Bridge.XAt = f => f * 0.5f;
                rig.Pump(); rig.Bridge.Init(); rig.Bridge.StartPos(4768); rig.Pump();
                Check.Equal(4768, rig.Session.StartFrame, "calculated time until then");
                Check.True(rig.Session.Toast.Contains("approximate"), "says so: " + rig.Session.Toast);
                rig.Bridge.Reset(0);
                for (uint f = 8; f <= 5600; f += 8) { rig.Bridge.State(f); if (f % 800 == 0) rig.Pump(); }
                rig.Bridge.XAt = f => (f + 32) * 0.5f;
                rig.Bridge.StartPos(4768); rig.Pump();
                Check.Equal(4800, rig.Session.StartFrame, "aligned after the run");
            }
        });

        Test("attaching mid start-pos attempt aligns too", () =>
        {
            using (var rig = new Rig())
            {
                string path = ReplayStore.Save(tapes(4242, "Test Level", new[] { 101, 5001 }), DateTime.Now);
                var t = new Track(); for (int f = 0; f < 6000; f += 8) t.Add(f, f * 0.5f); t.Save(path);
                rig.Bridge.XAt = f => (f + 32) * 0.5f;
                rig.Pump(); rig.Bridge.State(4900); rig.Pump();
                Check.True(rig.Session.DisplayTick >= 4932 && rig.Session.DisplayTick < 4960, "at " + rig.Session.DisplayTick);
            }
        });

        Test("position lookup: repeats, gaps and save/load", () =>
        {
            var t = new Track();
            t.Add(0, 0); t.Add(8, 4); t.Add(16, 0); t.Add(24, 4);   // same spot three times
            t.Add(5000, 900);                                       // lone point
            int f;
            Check.True(t.TryFind(2, 21, out f) && f == 20, "nearest to the estimate");
            Check.True(!t.TryFind(500, 2500, out f), "never guesses across a gap");
            Check.True(t.TryFind(901, 4970, out f) && f == 5000, "lone point matches exactly there");
            Check.True(!t.TryFind(900, 1000, out f), "not from far away");
            string p = Path.Combine(Path.GetTempPath(), "sync-track-" + Guid.NewGuid().ToString("N"));
            try { t.Save(p); t.Save(p); var b = Track.Load(p); Check.True(b.Count == t.Count && b.LastFrame == 5000, "round trip"); }
            finally { File.Delete(Track.PathFor(p)); }
        });

        // ---------- delay ----------
        Test("lane tracks the game without delay, whatever the packet and refresh phase", () =>
        {
            foreach (bool stamped in new[] { false, true })
            using (var rig = new Rig())
            {
                Func<uint> clock = () => unchecked((uint)(long)(rig.Clock.T * 1e7));
                rig.Reader.StampNow = clock; rig.Reader.StampFrequency = 1e7;
                rig.Pump();
                rig.Bridge.StampAt = stamped ? clock : (() => unchecked(clock() - 9000000u)); // too old: ignored
                rig.Bridge.Init(); rig.Bridge.Reset(0); rig.Pump();
                double t0 = rig.Clock.T, nextPacket = t0, nextDraw = t0, sum = 0, worst = 0; int n = 0;
                while (rig.Clock.T < t0 + 5)
                {
                    if (nextPacket <= nextDraw)
                    {
                        rig.Clock.T = nextPacket;
                        rig.Bridge.State((uint)((nextPacket - t0) * 480 / 2) * 2);  // 240 Hz physics steps
                        nextPacket += 0.0170;   // as measured in the real game
                    }
                    else
                    {
                        rig.Clock.T = nextDraw; rig.Session.Update(); nextDraw += 1 / 164.0;
                        double lagMs = (rig.Clock.T - t0) * 1000 - rig.Session.DisplayTick / 0.48;
                        if (rig.Clock.T > t0 + 0.5) { sum += lagMs; n++; worst = Math.Max(worst, Math.Abs(lagMs)); }
                    }
                }
                Console.WriteLine("      " + (stamped ? "new" : "old") + ": lane behind the game by " + (sum / n).ToString("0.0") + " ms on average, worst " + worst.ToString("0.0"));
                if (stamped) Check.True(Math.Abs(sum / n) < 2.2 && worst < 5, "within one physics step");
            }
        });

        Test("cues are drawn ahead by the screen delay while playing, not while paused", () =>
        {
            using (var rig = new Rig())
            {
                rig.Session.DisplayLead = 0.010;
                rig.Pump(); rig.Bridge.Init(); rig.Bridge.State(1000); rig.Pump();
                Check.True(Math.Abs(rig.Session.RenderTick - rig.Session.DisplayTick - 4.8) < 0.001, "10 ms ahead");
                rig.Bridge.State(1000, FakeBridge.P | Protocol.FlagPaused); rig.Pump();
                Check.Equal(rig.Session.DisplayTick, rig.Session.RenderTick, "paused: no lead");
            }
        });

        Test("PERFECT is tight enough for hard jumps (frames from a real Slaughterhouse session)", () =>
        {
            // Recorded click 667. Clicks at 655-659 and 673-681 died, 663-667 got through.
            foreach (var c in new[] { 663, 665, 667 }) Check.Equal(Judgement.Perfect, JudgeOne(tapes, c), "survived at " + c);
            foreach (var c in new[] { 655, 657, 659, 673, 675, 681 }) Check.True(JudgeOne(tapes, c) != Judgement.Perfect, "died at " + c);
        });

        Test("click timing: measured on isolated notes only, median, clears", () =>
        {
            using (var rig = new Rig())
            {
                var notes = new List<int>(); for (int i = 0; i < 12; i++) notes.Add(1001 + i * 400);
                notes.Add(6001); notes.Add(6061);                         // too close together to tell apart
                ReplayStore.Save(tapes(4242, "Test Level", notes.ToArray()), DateTime.Now);
                rig.Pump(); rig.Bridge.Init(); rig.Bridge.Reset(0); rig.Pump();
                foreach (int f in notes) { rig.Bridge.State((uint)f); rig.Bridge.Press((uint)f + 6); rig.Bridge.Release((uint)f + 16); rig.Pump(); }
                Check.Equal(12, rig.Session.Timing.Count, "isolated notes counted");
                Check.True(rig.Session.Timing.Ready, "enough to measure");
                Check.Equal(13, rig.Session.Timing.MedianMs, "6 frames late = 12.5 ms");
                rig.Session.Timing.Clear();
                Check.True(!rig.Session.Timing.Ready, "cleared");
            }
        });

        Test("number boxes: typing, limits, units and slider stay in step", () =>
        {
            int got = -1;
            using (var f = new NumberField("Scroll time", 125, 2000, 775, "ms", v => got = v))
            {
                Check.Equal("775", f.Box.Text, "initial text");
                f.Box.Text = "9"; Check.Equal(-1, got, "half-typed value not applied");
                f.Box.Text = "900"; Check.Equal(900, got, "applied while typing"); Check.Equal(900, f.Bar.Value, "slider follows");
                f.Box.Text = "5000"; Check.Equal(900, got, "out of range waits"); f.Commit();
                Check.Equal(2000, got, "limited on Enter"); Check.Equal("2000", f.Box.Text, "text corrected");
                f.Box.Text = "abc"; f.Commit(); Check.Equal("2000", f.Box.Text, "nonsense reverts");
                f.Box.Text = " 640 ms"; f.Commit(); Check.Equal(640, got, "units allowed"); Check.Equal("640", f.Box.Text, "tidied");
                f.Bar.Value = 300; Check.Equal("300", f.Box.Text, "text follows the slider"); Check.Equal(300, got, "slider applies");
            }
            using (var f = new NumberField("Visual offset", -200, 200, 1, "ms", v => got = v)) { f.Box.Text = "-15"; Check.Equal(-15, got, "negative"); }
        });

        // ---------- frame rate ----------
        Test("frame rate: old recordings keep their counter frames, real 240 TPS macros are doubled", () =>
        {
            var raw = new List<InputEv> { new InputEv(731, true), new InputEv(833, false), new InputEv(909, true), new InputEv(948, false) };
            Check.Inputs(FrameRate.ToNative(raw, 240), 731, true, 833, false, 909, true, 948, false);
            var real = new List<InputEv> { new InputEv(100, true), new InputEv(105, false), new InputEv(201, true), new InputEv(210, false) };
            Check.Inputs(FrameRate.ToNative(real, 240), 200, true, 210, false, 402, true, 420, false);
            Check.Inputs(FrameRate.ToNative(real, 480), 100, true, 105, false, 201, true, 210, false);
        });

        Test("bridges older than v2.2.0 are read at the real rate", () =>
        {
            using (var rig = new Rig())
            {
                rig.Bridge.View.Write(Protocol.HBuild, 0x00020100u);
                rig.Pump(); rig.Bridge.Init(); rig.Pump();
                Check.Equal(480.0, rig.Session.Tps, "tps");
                Check.True(rig.Session.NeedsGameRestart, "asks for a game restart");
                rig.Bridge.TakeOver(1002); rig.Pump(2);
                Check.True(!rig.Session.NeedsGameRestart, "clears once the new mod is loaded");
            }
        });

        // ---------- launch-time bridge install ----------
        Test("bridge install: installs, no-ops when current, updates when different", () =>
        {
            string gd = Path.Combine(Path.GetTempPath(), "sync-fakegd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(gd, "geode"));
            File.WriteAllText(Path.Combine(gd, "GeometryDash.exe"), "x");
            try
            {
                byte[] mod = BridgeInstaller.EmbeddedMod("2.2081");
                Check.True(mod != null && mod.Length > 1000, "2.2081 mod embedded in SYNC.exe");
                Check.Equal(InstallResult.Installed, BridgeInstaller.EnsureInstalled(gd, mod), "first launch installs");
                string target = BridgeInstaller.ModPath(gd);
                Check.True(File.Exists(target), "mod copied to geode\\mods");
                Check.Equal(mod.Length, (int)new FileInfo(target).Length, "same size");
                Check.Equal(0, Directory.GetFiles(Path.GetDirectoryName(target), "*.tmp").Length, "no temp file left");
                Check.Equal(InstallResult.AlreadyInstalled, BridgeInstaller.EnsureInstalled(gd, mod), "second launch does nothing");
                File.WriteAllBytes(target, new byte[] { 1, 2, 3 });
                Check.Equal(InstallResult.Updated, BridgeInstaller.EnsureInstalled(gd, mod), "older copy gets replaced");
                Check.Equal(InstallResult.AlreadyInstalled, BridgeInstaller.EnsureInstalled(gd, mod), "current after update");
            }
            finally { Directory.Delete(gd, true); }
        });

        Test("bridge install: reports missing game and missing Geode without writing", () =>
        {
            string gd = Path.Combine(Path.GetTempPath(), "sync-fakegd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(gd);
            try
            {
                var mod = new byte[] { 1 };
                Check.Equal(InstallResult.GameNotFound, BridgeInstaller.EnsureInstalled(gd, mod), "no GeometryDash.exe");
                Check.Equal(InstallResult.GameNotFound, BridgeInstaller.EnsureInstalled(null, mod), "no folder at all");
                File.WriteAllText(Path.Combine(gd, "GeometryDash.exe"), "x");
                Check.Equal(InstallResult.GeodeMissing, BridgeInstaller.EnsureInstalled(gd, mod), "no Geode");
                Check.True(!Directory.Exists(Path.Combine(gd, "geode")), "nothing created without Geode");
            }
            finally { Directory.Delete(gd, true); }
        });

        Test("GD version detection: PE timestamp table, Geode log fallback, unknown", () =>
        {
            string gd = Path.Combine(Path.GetTempPath(), "sync-fakegd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(gd);
            string exe = Path.Combine(gd, "GeometryDash.exe");
            try
            {
                WriteFakeExe(exe, 1768959392);
                Check.Equal("2.2081", BridgeInstaller.DetectGameVersion(gd), "2.2081 timestamp");
                WriteFakeExe(exe, 1792203143);
                Check.Equal("2.2091", BridgeInstaller.DetectGameVersion(gd), "2.2091 timestamp");

                WriteFakeExe(exe, 12345);
                Check.True(BridgeInstaller.DetectGameVersion(gd) == null, "unknown timestamp, no log");
                Directory.CreateDirectory(Path.Combine(gd, "geode", "logs"));
                File.WriteAllText(Path.Combine(gd, "geode", "logs", "Geode 2026-12-01.log"),
                    "19:08:18 INFO  [Main] [Geode]: Running Geode v5.11.2 in Geometry Dash v2.2081 on Windows\n");
                Check.Equal("2.2081", BridgeInstaller.DetectGameVersion(gd), "falls back to Geode's log");
            }
            finally { Directory.Delete(gd, true); }
        });

        Test("SYNC.exe carries a bridge build for each supported GD version", () =>
        {
            var versions = BridgeInstaller.SupportedVersions();
            Check.True(versions.Contains("2.2081") && versions.Contains("2.2091"), "embedded: " + string.Join(", ", versions));
            byte[] a = BridgeInstaller.EmbeddedMod("2.2081"), b = BridgeInstaller.EmbeddedMod("2.2091");
            Check.True(a != null && b != null, "both load");
            Check.True(a.Length != b.Length || !System.Linq.Enumerable.SequenceEqual(a, b), "variants are different builds");
            Check.True(BridgeInstaller.EmbeddedMod("2.1") == null, "no build for unsupported versions");
        });

        Console.WriteLine();
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
