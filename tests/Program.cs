using System;
using System.Collections.Generic;
using System.IO;
using R3.Core;

static class Program
{
    static int passed, failed;
    static void Check(string name, bool ok) { if (ok) passed++; else { failed++; Console.WriteLine("FAIL " + name); } }
    static bool Near(float a, float b, float e = 0.001f) => Math.Abs(a - b) <= e;
    static Rot Yaw(float deg) { double h = deg * Math.PI / 360; return new Rot(0, (float)Math.Sin(h), 0, (float)Math.Cos(h)); }

    static Pose Jet(float t)
    {
        if (t < 10) return new Pose(t, new Vec(100, 5, 200), Yaw(0));
        if (t < 20) { float d = t - 10; return new Pose(t, new Vec(100, 5, 200 + 12.5f * d * d), Yaw(0)); }
        float w = 0.353f, r = 250 / w, a = (t - 20) * w;
        return new Pose(t, new Vec(100 + r * (1 - (float)Math.Cos(a)), 5, 1450 + r * (float)Math.Sin(a)), Yaw(a * 57.29578f));
    }

    static void Motion()
    {
        var thin = new Thinner(0.015f, 0.15f); var track = new Track(); int offered = 0; Pose k;
        for (int i = 0; i <= 800; i++) { offered++; if (thin.Offer(Jet(i / 20f), out k)) track.Add(k); }
        if (thin.Finish(out k)) track.Add(k);
        float worst = 0, worstAngle = 0;
        for (float t = 0; t < 40; t += 0.0137f)
        {
            Pose real = Jet(t), got = track.At(t, true);
            worst = Math.Max(worst, (real.Position - got.Position).Length);
            worstAngle = Math.Max(worstAngle, Rot.Degrees(real.Rotation, got.Rotation));
        }
        Console.WriteLine($"  jet: {track.Count}/{offered} samples kept, worst error {worst * 100:F1} cm, {worstAngle:F2} deg");
        Check("flight stays within 10 cm", worst < 0.10f);
        Check("rotation stays within half a degree", worstAngle < 0.5f);
        Check("parked time is nearly free", CountBefore(track, 10) < 6);
        Check("holds before first and after last", track.At(-5).Position.X == 100 && (track.At(99).Position - Jet(40).Position).Length < 0.01f);
        var random = new Random(4); bool same = true;
        for (int i = 0; i < 2000; i++)
        {
            float t = (float)random.NextDouble() * 42 - 1; int at = track.Find(t);
            same &= (at == 0 || track[at].Time <= t) && (at + 1 >= track.Count || track[at + 1].Time > t);
        }
        Check("random jumps find the right sample", same);
        thin = new Thinner(0.005f, 0.3f); track = new Track();
        for (int i = 0; i <= 100; i++)
        {
            float t = i / 10f; var p = new Pose(t, new Vec(0, t < 6.05f ? 0 : -(t - 6) * 20, 0), Rot.Identity);
            if (thin.Offer(p, out k)) track.Add(k);
        }
        if (thin.Finish(out k)) track.Add(k);
        Check("a part stays on until it breaks", Near(track.At(5.9f).Position.Y, 0) && Near(track.At(5.95f, true).Position.Y, 0) && track.At(8).Position.Y < -39);
        thin = new Thinner(1, 1); track = new Track();
        for (int i = 0; i < 40; i++)
        {
            var p = new Pose(i * 0.1f, default, Rot.Identity, i < 20 ? NodeState.Active : NodeState.None);
            if (thin.Offer(p, out k)) track.Add(k);
        }
        if (thin.Finish(out k)) track.Add(k);
        Check("switching off is kept at its moment", track.At(1.85f).State == NodeState.Active && track.At(2.01f).State == NodeState.None);
        Check("empty track is hidden", new Track().At(3).State == NodeState.None);
    }
    static int CountBefore(Track t, float time) { int n = 0; for (int i = 0; i < t.Count; i++) if (t[i].Time < time) n++; return n; }

    static byte[] Sample(out int blocks)
    {
        var stream = new MemoryStream();
        var w = new TapeWriter(stream, new Dictionary<string, string> { ["map"] = "Heartland", ["mission"] = "Tést 1" });
        w.Rig(new Rig { Id = 1, Model = "jet", Paths = new[] { "body", "body/wing#1" } });
        w.Actor(new Actor { Id = 7, RigId = 1, Kind = ActorKind.Aircraft, Model = "jet", Name = "Pilot", Side = "BDF", Own = true, Born = 0,
            PaintIndex = 3, PaintName = "p", Fittings = new[] { new Fitting { Set = 1, Point = 2, RigId = 5, Model = "aam" } } });
        blocks = 0;
        for (int i = 0; i <= 1200; i++)
        {
            float t = i / 20f; Pose p = Jet(t % 40); p.Time = t;
            w.Body(7, p); w.Node(7, 1, new Pose(t, new Vec(i, 0, 0), Yaw(i))); w.Head(7, new Pose(t, new Vec(0, 1, 0), Yaw(5)));
            if (i % 200 == 0) w.Sky(new Sky { Time = t, Hour = 23.9f + i / 200 * 0.1f });
            w.Tick(t);
        }
        w.Shot(new Shot { Time = 9, End = 10, From = new Vec(0, 0, 0), Velocity = new Vec(100, 0, 0), To = new Vec(90, -5, 0), Colour = 0xff00ff });
        w.Shot(new Shot { Time = 8, End = 9 });
        w.Moment(new Moment { Time = 30, Kind = MomentKind.Blast, ActorId = 7, Text = "aam", Position = new Vec(1, 2, 3), Size = 9, Surface = 2 });
        w.Moment(new Moment { Time = 20, Kind = MomentKind.Launch, ActorId = 7 });
        w.Gone(7, 55); w.Finish(60);
        return stream.ToArray();
    }

    static void Files()
    {
        byte[] data = Sample(out _);
        Tape tape = TapeReader.Read(new MemoryStream(data));
        Actor a = tape.Actors[7];
        Check("info kept", tape.Get("map") == "Heartland" && tape.Get("mission") == "Tést 1" && tape.Get("none", "x") == "x");
        Check("whole file", !tape.Cut && tape.Length == 60);
        Check("actor kept", a.Name == "Pilot" && a.Own && a.Fittings.Length == 1 && a.Fittings[0].Model == "aam" && a.Fittings[0].Point == 2 && a.PaintIndex == 3);
        Check("tracks kept", a.Body.Count == 1201 && a.Nodes[1].Count == 1201 && tape.Head.Count == 1201 && tape.HeadActor == 7);
        Check("pose exact", (a.Body[500].Position - Jet(25).Position).Length < 0.001f && Rot.Degrees(a.Body[500].Rotation, Jet(25).Rotation) < 0.02f);
        Check("present until gone", a.Present(54.9f) && !a.Present(55) && !a.Present(-1));
        Check("events in order", tape.Moments[0].Kind == MomentKind.Launch && tape.Moments[1].Surface == 2 && tape.Shots[0].Time == 8);
        Check("event search", tape.MomentAfter(20) == 1 && tape.MomentAfter(19.9f) == 0 && tape.MomentAfter(31) == 2);
        Shot s = tape.Shots[1];
        Check("tracer starts and lands exactly", s.At(9).Length == 0 && Near((s.At(10) - s.To).Length, 0) && s.At(9.5f).X > 40);
        Check("night to morning passes midnight", tape.SkyAt(15).Hour < 0.2f || tape.SkyAt(15).Hour > 23.8f);
        Tape peek = TapeReader.Peek(new MemoryStream(data));
        Check("library peek", peek.Length == 60 && !peek.Cut && peek.Get("map") == "Heartland");
        bool safe = true; float best = 0;
        for (int size = 60; size < data.Length; size += 997)
        {
            var part = new byte[size]; Array.Copy(data, part, size);
            try { Tape t = TapeReader.Read(new MemoryStream(part)); safe &= t.Cut; best = Math.Max(best, t.Length); TapeReader.Peek(new MemoryStream(part)); }
            catch (Exception e) { safe = false; Console.WriteLine("  cut at " + size + ": " + e.Message); }
        }
        Check("crash-cut files still open", safe && best > 40);
        var bad = (byte[])data.Clone(); bad[data.Length / 2] ^= 0x55;
        Check("damaged block is noticed", TapeReader.Read(new MemoryStream(bad)).Cut);
        Check("other files refused", Throws(() => TapeReader.Read(new MemoryStream(new byte[500]))));
        var newer = (byte[])data.Clone(); newer[6] = 99;
        Check("newer version refused", Throws(() => TapeReader.Read(new MemoryStream(newer))));
        var w = new TapeWriter(new FullDisk(), new Dictionary<string, string>());
        for (int i = 0; i < 100; i++) { w.Body(1, Jet(i)); w.Tick(i); }
        w.Finish(100);
        Check("full disk is reported, not thrown", w.Failure != null);
    }
    sealed class FullDisk : MemoryStream
    { int n; public override void Write(byte[] b, int o, int c) { if ((n += c) > 40) throw new IOException("full"); base.Write(b, o, c); } }
    static bool Throws(Action a) { try { a(); return false; } catch (InvalidDataException) { return true; } }

    static void Clock()
    {
        var p = new Playhead(100) { Playing = true };
        p.Advance(1); Check("plays", Near(p.Time, 1));
        p.StepSpeed(1); p.Advance(1); Check("double speed", Near(p.Time, 3) && p.Speed == 2);
        for (int i = 0; i < 20; i++) p.StepSpeed(1); Check("speed limit", p.Speed == 16);
        for (int i = 0; i < 20; i++) p.StepSpeed(-1); Check("slow limit", p.Speed == 0.05f);
        p.SetSpeed(1); p.Jump(10); p.MarkIn(); p.Jump(12); p.MarkOut(); p.Jump(11.5f); int jumps = p.Jumps;
        p.Advance(1); Check("loops back", p.Time == 10 && p.Jumps == jumps + 1 && p.Playing);
        p.Jump(50); p.Advance(1); Check("outside the loop plays on", Near(p.Time, 51));
        p.Reverse = true; p.Advance(1); Check("plays backwards", Near(p.Time, 50));
        p.Jump(0.5f); p.Advance(1); Check("backwards stops at start", p.Time == 0 && !p.Playing && !p.Reverse);
        p.Playing = true; p.Jump(99.5f); p.Advance(1); Check("stops at end", p.Time == 100 && !p.Playing);
        p.Toggle(); Check("play at the end restarts", p.Time == 0 && p.Playing);
        p.Jump(float.NaN); Check("bad jump is safe", p.Time == 0); p.Jump(1e9f); Check("jump limit", p.Time == 100);
        p.Jump(5); p.MarkOut(); Check("end before start drops start", p.LoopFrom == null && p.LoopTo == 5);
        Check("clock text", Playhead.Clock(96.4f) == "01:36" && Playhead.Clock(3725) == "1:02:05" && Playhead.Clock(-3) == "00:00");
    }

    static void Rails()
    {
        var rail = new Rail(); Check("empty rail", !rail.At(1, null, out _));
        rail.Put(new RailKey { Time = 10, Fov = 60, Position = new Vec(100, 0, 0), Rotation = Yaw(90) });
        rail.Put(new RailKey { Time = 0, Fov = 30, Position = new Vec(0, 0, 0), Rotation = Yaw(0) });
        Check("sorted", rail.Keys[0].Time == 0);
        rail.At(5, null, out RailView mid); Check("halfway", Near(mid.Position.X, 50) && Near(mid.Fov, 45) && Rot.Degrees(mid.Rotation, Yaw(45)) < 0.1f);
        rail.Put(new RailKey { Time = 5, Fov = 50, Position = new Vec(50, 80, 0), Rotation = Yaw(10) });
        rail.At(5, null, out mid); Check("passes through keys", Near(mid.Position.Y, 80));
        rail.At(4.999f, null, out RailView a); rail.At(5.001f, null, out RailView b); Check("no jump at a key", (a.Position - b.Position).Length < 0.1f);
        rail.At(-5, null, out mid); Check("holds first", mid.Position.X == 0); rail.At(99, null, out mid); Check("holds last", mid.Position.X == 100);
        rail.Put(new RailKey { Time = 5.01f, Fov = 50 }); Check("same moment replaces", rail.Keys.Count == 3);
        Rail back = Rail.Load(rail.Save()); Check("saves and loads", back.Keys.Count == 3 && back.Keys[2].Position.X == 100);
        Check("bad rail file is empty", Rail.Load("junk\n1 2").Keys.Count == 0 && Rail.Load(null).Keys.Count == 0 && Rail.Load("R3RAIL 1\nNaN 1 1 1 1 1 1 1 1").Keys.Count == 0);
    }

    static void Spots()
    {
        Check("REC starts at the top middle", Near(Spot.Place(0.5f, 1920, 150), 885) && Near(Spot.Place(1, 1080, 38), 1030));
        Check("REC stays on screen", Spot.Place(Spot.Share(-500, 1920, 150, 0.5f), 1920, 150) == 12 && Near(Spot.Place(Spot.Share(9999, 1920, 150, 0.5f), 1920, 150), 1758));
        Check("REC stays where it is dropped", Near(Spot.Place(Spot.Share(640, 1920, 150, 0.5f), 1920, 150), 640, 0.01f));
        Check("REC keeps its edge when the screen changes", Near(Spot.Place(Spot.Share(1758, 1920, 150, 0.5f), 1280, 150), 1118));
        Check("odd REC positions are safe", Spot.Share(5, 100, 150, 0.5f) == 0.5f && Spot.Share(float.NaN, 1920, 150, 0.5f) == 0.5f && Spot.Place(float.NaN, 1920, 150) == 12);
    }

    static int Main()
    {
        Motion(); Files(); Clock(); Rails(); Spots(); DirectorTests.Run(Check); DetailTests.Run(Check); EditTests.Run(Check);
        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed;
    }
}
