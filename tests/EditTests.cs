using System;
using R3.Core;

static class EditTests
{
    static Rot Turn(float deg, int axis)
    {
        double h = deg * Math.PI / 360; float s = (float)Math.Sin(h);
        return new Rot(axis == 0 ? s : 0, axis == 1 ? s : 0, axis == 2 ? s : 0, (float)Math.Cos(h));
    }
    static float Far(Vec a, Vec b) => (a - b).Length;

    public static void Run(Action<string, bool> check)
    {
        Turning(check); Path(check); Scenes(check); Shaking(check); Videos(check); Heads(check); Quietly(check); Keeping(check); Aiming(check);
    }

    static void Turning(Action<string, bool> check)
    {
        Rot yaw = Turn(90, 1), roll = Turn(30, 2);
        check("a quarter turn sends forward to the right", Far(yaw * new Vec(0, 0, 1), new Vec(1, 0, 0)) < 1e-4f);
        check("turning back undoes a turn", Far(yaw.Inverse() * (yaw * new Vec(1, 2, 3)), new Vec(1, 2, 3)) < 1e-4f);
        check("turns combine like turning twice", Far((yaw * roll) * new Vec(1, 2, 3), yaw * (roll * new Vec(1, 2, 3))) < 1e-4f);
    }

    static void Path(Action<string, bool> check)
    {
        float now = 0;
        Vec Spot(float t) => new Vec(250 * t, 1000, 30 * (float)Math.Sin(t));
        Rot Facing(float t) => Turn(90 + 20 * t, 1) * Turn(15 * t, 2);
        bool Jet(int id, out Vec p, out Rot r) { p = Spot(now); r = Facing(now); return id == 7; }

        foreach (Hold hold in new[] { Hold.World, Hold.Follow, Hold.Locked })
        {
            now = 3;
            var key = new RailKey { Time = 3, Actor = 7, Hold = hold };
            Vec eye = Spot(3) + new Vec(5, 6, 7); Rot look = Turn(40, 1);
            Rail.Attach(key, eye, look, Jet);
            RailView back = Rail.Place(key, Jet);
            check(hold + " point gives back the view it was made from", Far(back.Position, eye) < 0.01f && Rot.Degrees(back.Rotation, look) < 0.05f);
            now = 5; back = Rail.Place(key, Jet);
            float gone = Far(back.Position, eye), near = Far(back.Position, Spot(5));
            check(hold + " point moves the right way", hold == Hold.World ? gone < 0.01f : Math.Abs(near - new Vec(5, 6, 7).Length) < 0.01f);
            check(hold + " point turns the right way", hold == Hold.Locked == Rot.Degrees(back.Rotation, look) > 5);
        }
        var lost = new RailKey { Actor = 99, Hold = Hold.Follow }; Rail.Attach(lost, new Vec(1, 1, 1), Rot.Identity, Jet);
        check("a point on an unknown unit stays in the world", lost.Hold == Hold.World && lost.Actor == -1 && lost.Position.X == 1);

        var rail = new Rail(); float[] times = { 0, 1, 4, 4.8f, 9 };
        for (int i = 0; i < times.Length; i++) rail.Put(new RailKey { Time = times[i], Fov = 40 + i * 8, Position = new Vec(i * 40, i % 2 * 30, i * i * 5), Rotation = Turn(i * 55, 1) * Turn(i % 2 * 25, 0) });
        const float d = 0.002f; float corner = 0, spin = 0; bool through = true, sane = true;
        for (int i = 0; i < times.Length; i++)
        {
            rail.At(times[i], null, out RailView v); through &= Far(v.Position, rail.Keys[i].Position) < 0.01f && Rot.Degrees(v.Rotation, rail.Keys[i].Rotation) < 0.05f;
            if (i == 0 || i == times.Length - 1) continue;
            rail.At(times[i] - d, null, out RailView a); rail.At(times[i] + d, null, out RailView b);
            corner = Math.Max(corner, Far((v.Position - a.Position) * (1 / d), (b.Position - v.Position) * (1 / d)));
            Rot before = a.Rotation.Inverse() * v.Rotation, after = v.Rotation.Inverse() * b.Rotation;
            spin = Math.Max(spin, Rot.Degrees(before, after) / d);
        }
        for (float t = -1; t < 10; t += 0.01f) { rail.At(t, null, out RailView v); sane &= v.Position.Finite && v.Fov > 20 && v.Fov < 90; }
        Console.WriteLine($"  path: speed changes by {corner:F2} m/s and turning by {spin:F2} deg/s across a point");
        check("path goes through every point", through);
        check("no sudden change of speed at a point", corner < 1.5f);
        check("no sudden change of turning at a point", spin < 3);
        check("path stays sensible everywhere", sane);

        rail.Keys[2].Pass = Pass.Stop;
        rail.At(4 - 0.01f, null, out RailView s1); rail.At(4 + 0.01f, null, out RailView s2);
        check("stops at a stop point", Far(s1.Position, s2.Position) / 0.02f < 1);
        rail.Keys[0].Pass = Pass.Even; rail.At(0.25f, null, out RailView e1); rail.At(0.5f, null, out RailView e2);
        check("even speed is even", Far(e1.Position * 2, e2.Position) < 0.01f);

        rail.Aim = 7; rail.Keys[1].Hold = Hold.Locked; rail.Keys[1].Actor = 7;
        Rail copy = Rail.Load(rail.Save());
        check("path file keeps everything", copy.Aim == 7 && copy.Keys.Count == 5 && copy.Keys[1].Hold == Hold.Locked && copy.Keys[1].Actor == 7 && copy.Keys[2].Pass == Pass.Stop && copy.Keys[4].Fov == 72);
        Rail old = Rail.Load("R3RAIL 1\n1 60 1 2 3 0 0 0 1\n5 50 4 5 6 0 0 0 1\n");
        check("paths from version 1.0.0 still open", old.Keys.Count == 2 && old.Keys[1].Position.Z == 6 && old.Keys[0].Hold == Hold.World && old.Aim == -1);
        RailKey moved = copy.Keys[0]; copy.Move(moved, 20); copy.At(4.8f, null, out RailView m);
        check("a dragged point changes place in the order", copy.Keys[4] == moved && m.Position.Finite);
        copy.Move(copy.Keys[0], copy.Keys[1].Time); copy.At(copy.Keys[1].Time, null, out m);
        check("two points at one moment are safe", m.Position.Finite);
    }

    static void Scenes(Action<string, bool> check)
    {
        var reel = new Reel();
        check("empty edit", reel.Find(5) == -1 && reel.First == -1 && reel.Black(5) == 0 && !reel.Skips(5, false, out _, out _) && reel.Speed(5) == 1);
        reel.Put(new Clip { Start = 10, Shot = 1 });
        reel.Put(new Clip { Start = 30, Shot = 3, Speed = 0.25f, Join = Join.Glide, Title = "50% ~ Über cut\u00e9 1" });
        reel.Put(new Clip { Start = 20, Skip = true });
        reel.Put(new Clip { Start = 40, Join = Join.Fade, Look = 2 });
        reel.Put(new Clip { Start = 50, Skip = true });
        check("scenes are in order", reel.Clips[1].Start == 20 && reel.Clips[3].Look == 2);
        check("finds the scene on now", reel.Find(0) == 0 && reel.Find(10) == 0 && reel.Find(29.9f) == 1 && reel.Find(30) == 2 && reel.Find(999) == 4);
        check("skips a part", reel.Skips(20, false, out float to, out bool ended) && to == 30 && !ended && !reel.Skips(15, false, out _, out _));
        check("skips it backwards too", reel.Skips(29, true, out to, out ended) && to < 20 && to > 19.9f && !ended);
        check("stops at the end of the edit", reel.Skips(51, false, out to, out ended) && ended && to < 50 && to > 49.9f && !reel.Skips(to, false, out _, out _));
        check("speed follows the scene", reel.Speed(12) == 1 && reel.Speed(35) == 0.25f && reel.Speed(45) == 1);
        check("fade is black at the cut and clear around it", reel.Black(40) > 0.99f && reel.Black(39.99f) > 0.9f && reel.Black(38) == 0 && reel.Black(41) == 0);
        reel.Words(30, out float at0); string words = reel.Words(30.5f, out float full); reel.Words(31.5f, out float after);
        check("words come and go in real seconds", at0 == 0 && words.StartsWith("50%") && full > 0.9f && after == 0);
        Reel copy = Reel.Load(reel.Save());
        check("edit file keeps everything", copy.Clips.Count == 5 && copy.Clips[2].Title == reel.Clips[2].Title && copy.Clips[2].Speed == 0.25f && copy.Clips[2].Shot == 3 && copy.Clips[1].Skip && copy.Clips[3].Join == Join.Fade && copy.Clips[3].Look == 2);
        check("bad edit files are safe", Reel.Load(null).Clips.Count == 0 && Reel.Load("R3EDIT 1\nNaN 1\nrubbish").Clips.Count == 0);
        var glide = new Reel(); glide.Put(new Clip { Start = 0, Speed = 1 }); glide.Put(new Clip { Start = 10, Speed = 0.2f, Join = Join.Glide });
        check("speed glides", glide.Speed(10) == 1 && glide.Speed(10.3f) < 0.7f && glide.Speed(10.3f) > 0.5f && glide.Speed(10.6f) == 0.2f);
        var skipAll = new Reel(); skipAll.Put(new Clip { Start = 0, Skip = true });
        check("an edit with nothing in it cannot loop", skipAll.First == -1 && skipAll.Skips(5, false, out to, out ended) && ended && to == 5);
        Look mixed = Looks.All[7].Mix(1.5f, new Look { Saturation = -50 });
        Look none = Looks.All[0].Mix(1, default);
        check("looks stay inside their limits", mixed.Saturation == -100 && none.Contrast == 0 && none.Exposure == 0 && none.Shadows.Length == 0);
    }

    static void Videos(Action<string, bool> check)
    {
        var reel = new Reel(); reel.Put(new Clip { Start = 10 }); reel.Put(new Clip { Start = 20, Skip = true }); reel.Put(new Clip { Start = 30, Speed = 0.5f }); reel.Put(new Clip { Start = 34, Speed = 4 });
        check("length of an edit", Math.Abs(reel.Lasts(54) - 23) < 0.3f && new Reel().Lasts(50) == 0);
        byte[] rgba = new byte[4 * 2 * 4], yuv = new byte[4 * 2 * 3 / 2];
        void Fill(int from, byte r, byte g, byte b) { for (int i = from; i < from + 4; i++) { rgba[i * 4] = r; rgba[i * 4 + 1] = g; rgba[i * 4 + 2] = b; } }
        bool Near(int a, int b) => Math.Abs(a - b) <= 1;
        Fill(0, 255, 255, 255); Fill(4, 0, 0, 0); Footage.Colours(rgba, yuv, 4, 2, false);
        check("white and black", Near(yuv[0], 235) && Near(yuv[4], 16) && Near(yuv[8], 128) && Near(yuv[9], 128));
        Footage.Colours(rgba, yuv, 4, 2, true); check("upside down", Near(yuv[0], 16) && Near(yuv[4], 235));
        Fill(0, 255, 0, 0); Fill(4, 255, 0, 0); Footage.Colours(rgba, yuv, 4, 2, false); check("red", Near(yuv[0], 63) && Near(yuv[8], 102) && Near(yuv[9], 240));
        Fill(0, 0, 0, 255); Fill(4, 0, 0, 255); Footage.Colours(rgba, yuv, 4, 2, false); check("blue", Near(yuv[0], 32) && Near(yuv[8], 240) && Near(yuv[9], 118));
        foreach (int rate in new[] { 44100, 48000, 96000, 192000, 32000 })
        {
            var mix = new Mixdown(2, rate); int made = 0; float jump = 0, before = 0; bool first = true;
            for (int block = 0; block < 60; block++)
            {
                int n = rate / 60; var s = new float[n * 2];
                for (int i = 0; i < n; i++) s[i * 2] = s[i * 2 + 1] = (float)Math.Sin((block * n + i) * 2 * Math.PI * 440 / rate) * 0.5f;
                short[] got = mix.Add(s, s.Length); made += got.Length / 2;
                for (int i = 0; i < got.Length; i += 2) { float v = got[i] / 32767f; if (!first) jump = Math.Max(jump, Math.Abs(v - before)); before = v; first = false; }
            }
            check("sound at " + rate, Math.Abs(made - (double)mix.Rate * (rate / 60 * 60) / rate) < 3 && jump < 0.034f);
        }
        short[] six = new Mixdown(6, 48000).Add(new[] { 0, 0, 0.5f, 1, 0, 0 }, 6); check("voices in the centre reach both sides", six.Length == 2 && six[0] == six[1] && Math.Abs(six[0] - 11585) < 3);
        string file = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test.mp4"); string problem = "";
        var work = new System.Threading.Thread(() =>
        {
            try
            {
                const int w = 1280, h = 720; byte[] p = new byte[w * h * 4], q = new byte[w * h * 3 / 2]; var mix = new Mixdown(2, 48000);
                using (var mp4 = new Mp4(file, w, h, 60, Footage.Bits(w, h, 60), 48000))
                {
                    for (int f = 0; f < 120; f++)
                    {
                        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int i = (y * w + x) * 4; bool box = x >= f * 8 && x < f * 8 + 100 && y < 100; p[i] = (byte)(box ? 255 : 200); p[i + 1] = (byte)(box ? 0 : 100); p[i + 2] = (byte)(box ? 0 : 50); }
                        Footage.Colours(p, q, w, h, false); mp4.Add(q, q.Length);
                        var s = new float[1600]; for (int i = 0; i < 800; i++) s[i * 2] = s[i * 2 + 1] = (float)Math.Sin((f * 800 + i) * 2 * Math.PI * 440 / 48000) * 0.5f;
                        mp4.Add(mix.Add(s, s.Length));
                    }
                    mp4.Finish();
                }
            }
            catch (Exception e) { problem = e.ToString(); }
        });
        work.Start(); work.Join();
        if (problem.Length > 0) Console.WriteLine(problem);
        check("video file is written", problem.Length == 0 && new System.IO.FileInfo(file).Length > 10000);
    }

    static void Shaking(Action<string, bool> check)
    {
        foreach (Shake kind in new[] { Shake.Handheld, Shake.Rough, Shake.Engine })
        {
            float most = 0, sum = 0; int n = 0;
            for (float t = 0; t < 600; t += 0.0167f) { Vec v = Shaker.At(kind, t); most = Math.Max(most, v.Length); sum += v.X; n++; }
            check(kind + " shake is there, small and centred", most > 0.1f && most < 2.2f && Math.Abs(sum / n) < 0.1f);
        }
        check("no shake when off, same shake every time", Shaker.At(Shake.Off, 5).Length == 0 && Shaker.At(Shake.Rough, 5.5f).X == Shaker.At(Shake.Rough, 5.5f).X);
        float Peak(float size, float far) { float most = 0; for (float t = 0; t < 12; t += 0.01f) most = Math.Max(most, Shaker.Blast(t, size, far).Length); return most; }
        check("near explosions shake more than far ones", Peak(100, 80) > 0.5f && Peak(100, 80) > Peak(100, 800) * 3 && Peak(100, 9000) == 0);
        check("the jolt waits for the sound", Shaker.Blast(0.9f, 100, 340).Length == 0 && Shaker.Blast(1.1f, 100, 340).Length > 0 && Shaker.Blast(5, 100, 340).Length == 0);
    }

    internal static void Quietly(Action<string, bool> check)
    {
        var q = new Quiet();
        void Run(float seconds, bool touched, bool allowed) { for (float t = 0; t < seconds; t += 0.01f) q.Tick(0.01f, touched, allowed); }
        Run(2.8f, false, true); check("menus stay for a moment", !q.Away);
        Run(0.4f, false, true); check("menus fade when nothing is touched", q.Away);
        q.Tick(0.01f, true, true); check("a touch brings them back at once", !q.Away);
        Run(10, true, true); check("menus stay while something is held", !q.Away);
        Run(10, false, false); check("menus stay while paused", !q.Away);
        q.Moved(500, 500);
        check("a shaking desk is not a movement", !q.Moved(502, 499) && !q.Moved(498, 501) && q.Moved(520, 500));
        bool slow = false; for (int i = 0; i < 20; i++) slow |= q.Moved(520 + i, 500); check("a slow movement counts", slow);
    }

    static void Keeping(Action<string, bool> check)
    {
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "r3keeper-" + Guid.NewGuid().ToString("N")); System.IO.Directory.CreateDirectory(dir);
        string file = System.IO.Path.Combine(dir, "a.r3edit"), now = ""; bool Good(string t) => t.StartsWith("ok");
        string On(string f) => System.IO.File.Exists(f) ? System.IO.File.ReadAllText(f) : null;
        var k = new Keeper(file, () => now);
        check("nothing to save, nothing written", k.Read(Good) == null && !k.Tick(5) && On(file) == null);
        now = "ok 1"; bool early = k.Tick(0.4f), late = k.Tick(0.7f);
        check("a change saves itself within a second", !early && late && On(file) == "ok 1");
        check("no writing without a change", !k.Tick(5) && !k.Save());
        now = "ok 2"; k.Save(); check("the version before stays as a spare", On(file) == "ok 2" && On(file + ".bak") == "ok 1" && On(file + ".new") == null);
        now = ""; k.Save(); check("removing everything leaves a spare", On(file) == null && On(file + ".bak") == "ok 2");
        System.IO.File.WriteAllText(file, "broken"); now = "";
        var again = new Keeper(file, () => now); check("a damaged file opens the spare and is put aside", again.Read(Good) == "ok 2" && On(file + ".damaged") == "broken");
        now = "ok 3"; again.Save(); check("a damaged file never becomes the spare", On(file) == "ok 3" && On(file + ".bak") == "ok 2");
        int said = 0; now = "ok 4"; again.Trouble = p => said++;
        using (new System.IO.FileStream(file, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None)) { again.Save(); again.Save(); }
        check("a locked file is reported once and keeps its content", said == 1 && again.Failing && On(file) == "ok 3");
        check("and is saved when it is free again", again.Tick(2) && !again.Failing && On(file) == "ok 4");
        System.IO.Directory.Delete(dir, true);
    }

    static void Aiming(Action<string, bool> check)
    {
        var flash = new Track(); void At(float t, bool on) => flash.Add(new Pose(t, default, Rot.Identity, on ? NodeState.Active | NodeState.Emitting : NodeState.Active));
        At(0, false); At(1, true); At(1.05f, false); At(1.1f, true); At(1.2f, false); At(5, true); At(5.1f, false);
        var spells = Spells.Of(flash, 0.2f);
        check("muzzle flashes become bursts", spells.Count == 2 && spells[0].Start == 1 && spells[0].End == 1.2f && spells[1].Start == 5 && spells[1].End == 5.1f);
        check("no flashes, no bursts", Spells.Of(new Track(), 0.2f).Count == 0);
        float yaw = 5, pitch = 5; bool Near(float a, float b) => Math.Abs(a - b) < 0.05f;
        check("looks east", Sight.To(new Vec(0, 0, 0), new Vec(100, 0, 0), ref yaw, ref pitch) && Near(yaw, 90) && Near(pitch, 0));
        check("looks up to a plane", Sight.To(new Vec(10, 0, 10), new Vec(10, 100, 110), ref yaw, ref pitch) && Near(yaw, 0) && Near(pitch, -45));
        yaw = 33; check("straight overhead does not spin", Sight.To(new Vec(0, 0, 0), new Vec(0, 100, 0), ref yaw, ref pitch) && yaw == 33 && Near(pitch, -90));
        yaw = 7; pitch = 8; check("nothing to look at changes nothing", !Sight.To(new Vec(1, 2, 3), new Vec(1, 2, 3), ref yaw, ref pitch) && yaw == 7 && pitch == 8);
        var reel = new Reel(); reel.Put(new Clip { Start = 1, Locked = true, Yaw = 12.5f, Actor = 4, Title = "land ing" }); reel.Put(new Clip { Start = 2, Title = "x" });
        Reel back = Reel.Load(reel.Save());
        check("a locked scene is remembered", back.Clips.Count == 2 && back.Clips[0].Locked && back.Clips[0].Yaw == 12.5f && back.Clips[0].Title == "land ing" && !back.Clips[1].Locked && back.Clips[1].Title == "x");
        check("other scenes still open in older versions", reel.Save().Split('\n')[2].Split(' ').Length == 19);
    }

    static void Heads(Action<string, bool> check)
    {
        var track = new Track(); var random = new Random(3);
        for (int i = 0; i <= 200; i++) track.Add(new Pose(i * 0.05f, new Vec(0, 1, 0), Turn(i * 0.5f + (float)random.NextDouble() * 4 - 2, 1)));
        float Rough(float seconds) { float sum = 0; for (float t = 2; t < 8; t += 0.05f) sum += Rot.Degrees(Steady.At(track, t, seconds).Rotation, Turn(t * 10, 1)); return sum; }
        check("head movement gets calmer without lagging", Rough(0.5f) < Rough(0) * 0.5f);
    }
}
