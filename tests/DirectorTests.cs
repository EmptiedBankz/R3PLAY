using System;
using System.Collections.Generic;
using System.IO;
using R3.Core;

static class DirectorTests
{
    static Actor Unit(Tape t, int id, ActorKind kind, string side, float born, float gone, Func<float, Vec> path)
    {
        var a = new Actor { Id = id, Kind = kind, Side = side, Name = "unit " + id, Born = born };
        if (gone < t.Length) a.Gone = gone;
        for (float s = born; s <= Math.Min(gone, t.Length); s += 0.1f) a.Body.Add(new Pose(s, path(s), Rot.Identity));
        t.Actors[id] = a;
        return a;
    }

    static Actor Weapon(Tape t, int id, string side, int owner, int target, float born, float hit, Func<float, Vec> path, bool blast = true, byte surface = 5)
    {
        Actor w = Unit(t, id, ActorKind.Missile, side, born, hit + 1, path);
        w.Owner = owner; w.Aims.Add(new Aim { Time = born, Target = target });
        if (blast) t.Moments.Add(new Moment { Time = hit, Kind = MomentKind.Blast, ActorId = id, Position = path(hit), Size = 70, Surface = surface });
        return w;
    }

    static Vec Jet(float s) => new Vec(s * 250, 3000, 0);
    static Vec Between(Vec a, Vec b, float from, float to, float s) => Vec.Lerp(a, b, Math.Max(0, Math.Min(1, (s - from) / (to - from))));

    static Tape Battle()
    {
        var t = new Tape { Length = 300 };
        Unit(t, 1, ActorKind.Aircraft, "A", 0, 999, Jet);
        Unit(t, 2, ActorKind.Vehicle, "B", 0, 999, s => new Vec(20000, 0, 3000));
        Unit(t, 3, ActorKind.Aircraft, "B", 0, 200, s => new Vec(s * 240, 3500, 9000));
        Unit(t, 4, ActorKind.Vehicle, "B", 0, 999, s => new Vec(26000, 0, -2000));
        Unit(t, 5, ActorKind.Aircraft, "A", 0, 999, s => new Vec(s * 250, 3000, 500));
        Weapon(t, 10, "B", 2, 1, 40, 55, s => Between(new Vec(20000, 0, 3000), Jet(55), 40, 55, s), surface: 1);
        Weapon(t, 11, "A", 1, 2, 80, 100, s => Between(Jet(80), new Vec(20000, 0, 3000), 80, 100, s));
        Weapon(t, 12, "A", 1, 4, 110, 125, s => Between(Jet(110), new Vec(26000, 0, -2000), 110, 125, s));
        Weapon(t, 13, "A", 1, 3, 170, 185, s => Between(Jet(170), new Vec(185 * 240, 3500, 9000), 170, 185, s), surface: 1);
        Weapon(t, 14, "B", 4, 1, 175, 190, s => Between(new Vec(26000, 0, -2000), Jet(190), 175, 190, s), surface: 1);
        Weapon(t, 15, "B", 2, 5, 220, 230, s => Between(new Vec(20000, 0, 3000), Jet(230), 220, 230, s), surface: 1);
        t.Moments.Sort((a, b) => a.Time.CompareTo(b.Time));
        return t;
    }

    static bool Whole(List<Scene> film, float from, float to)
    {
        if (film.Count == 0 || Math.Abs(film[0].Start - from) > 0.01f || Math.Abs(film[film.Count - 1].End - to) > 0.02f) return false;
        for (int i = 1; i < film.Count; i++) if (Math.Abs(film[i].Start - film[i - 1].End) > 0.01f) return false;
        return film.TrueForAll(s => s.End > s.Start);
    }

    static void Miss(Action<string, bool> check)
    {
        var rules = new DirectorRules { Rest = 30, Weapons = true, Shooters = true };
        var burst = new Vec(14000, 1500, 0);
        List<Scene> Film(byte surface, Vec end, int target, int seed, float targetGone = 999)
        {
            var t = new Tape { Length = 100 };
            Unit(t, 1, ActorKind.Aircraft, "A", 0, 999, Jet);
            Unit(t, 2, ActorKind.Vehicle, "B", 0, targetGone, s => new Vec(20000, 0, 3000));
            Unit(t, 3, ActorKind.Aircraft, "B", 0, 999, s => new Vec(14000, 1500, 100));
            Weapon(t, 10, "A", 1, target, 30, 45, s => Between(Jet(30), end, 30, 45, s), surface: surface);
            t.EndWeapons();
            return Director.Plan(t, 1, rules, seed);
        }
        bool back = true, whole = true, seen = true, ground = true, near = true, decoyed = true, unaimed = true;
        for (int seed = 0; seed < 200; seed++)
        {
            List<Scene> film = Film(1, burst, 2, seed);
            whole &= Whole(film, 0, 100);
            back &= !film.Exists(s => s.Angle == Angle.Impact) && film[Director.At(film, 45.5f)].Actor == 1;
            seen &= film[Director.At(film, 45.2f)].Actor == 10;
            ground &= Film(5, new Vec(19000, 0, 3000), 2, seed).Exists(s => s.Angle == Angle.Impact);
            near &= Film(1, new Vec(20000, 30, 3000), 2, seed).Exists(s => s.Angle == Angle.Impact) && Film(1, new Vec(20000, 100, 3000), 2, seed, 45.5f).Exists(s => s.Angle == Angle.Impact);
            film = Film(1, burst, 3, seed);
            decoyed &= film.TrueForAll(s => s.Actor != 3) && film[Director.At(film, 45.5f)].Actor == 1;
            unaimed &= !Film(1, burst, -1, seed).Exists(s => s.Angle == Angle.Impact);
        }
        check("a miss in the air never zooms out", back && unaimed);
        check("a miss shows its explosion, then returns at once", seen && whole);
        check("a missile that passes an aircraft does not chase it", decoyed);
        check("ground hits and air bursts over the target still zoom out", ground && near);

        var o = new Tape { Length = 60 };
        Actor spent = Weapon(o, 1, "A", -1, -1, 0, 10, s => new Vec(Math.Min(s, 10) * 200, 500, 0));
        spent.Gone = 12;
        Actor dud = Unit(o, 2, ActorKind.Missile, "A", 0, 999, s => new Vec(Math.Min(s, 20) * 200, 500 - Math.Min(s, 20) * 25, 0));
        Actor sinking = Unit(o, 6, ActorKind.Missile, "A", 0, 999, s => new Vec(Math.Min(s, 20) * 200, s < 20 ? 500 - s * 25 : -(s - 20) * 2, 0));
        Actor flying = Unit(o, 3, ActorKind.Missile, "A", 0, 999, s => new Vec(s * 200, 500, 0));
        Actor waiting = Unit(o, 4, ActorKind.Missile, "A", 0, 999, s => new Vec(Math.Max(0, s - 5) * 200, 500, 0));
        Actor parked = Unit(o, 5, ActorKind.Vehicle, "A", 0, 999, s => default);
        o.EndWeapons();
        check("a weapon is gone the moment it explodes", spent.Gone == 10);
        check("a dud is gone once it lies still", Math.Abs(dud.Gone - 20) < 0.2f && Math.Abs(sinking.Gone - 20) < 0.2f);
        check("weapons in flight and parked units stay", flying.Present(59) && waiting.Present(59) && parked.Present(59));
    }

    internal static void Run(Action<string, bool> check)
    {
        Tape t = Battle();
        var rules = new DirectorRules { Rest = 30, Weapons = true, Shooters = true };
        bool whole = true, enemy = true, aftershot = true, only = true, ground = true, air = true, rest = true, home = true, breaks = true;
        for (int seed = 0; seed < 300; seed++)
        {
            List<Scene> film = Director.Plan(t, 1, rules, seed);
            Scene At(float s) { int i = Director.At(film, s); return i < 0 ? default : film[i]; }
            whole &= Whole(film, 0, 300);
            enemy &= At(38).Angle == Angle.Shooter && At(38).Actor == 2 && At(41).Angle == Angle.Shooter;
            aftershot &= At(43).Actor == 1;
            only &= film.TrueForAll(s => s.Actor != 5 && s.Actor != 15);
            ground &= At(97).Angle == Angle.Weapon && At(97).Actor == 11 && At(99).Angle == Angle.Impact && At(103).Angle == Angle.Impact && At(105).Actor == 1;
            rest &= film.TrueForAll(s => s.Actor != 12);
            air &= At(184).Angle == Angle.Weapon && At(184.7f).Angle == Angle.Chase && At(184.7f).Actor == 3 && At(189).Actor == 3 && At(191).Actor == 1;
            breaks &= At(174).Angle == Angle.Shooter && At(174).Actor == 4 && At(179).Actor == 13;
            home &= At(20).Actor == 1 && At(150).Actor == 1 && At(260).Actor == 1;
            for (int i = 1; i < film.Count; i++) if (film[i].Actor == 1 && film[i - 1].Actor == 1) whole &= film[i].Angle != film[i - 1].Angle;
        }
        check("the film has no gaps or repeats", whole);
        check("an enemy is on camera before and as it shoots", enemy);
        check("then the camera returns to the pilot", aftershot);
        check("shots at other aircraft are ignored", only);
        check("ground hits: follow, zoom out, watch, return", ground);
        check("air hits: follow, chase the enemy, return", air);
        check("the cooldown skips the next weapon", rest);
        check("a new enemy shot interrupts a flying weapon", breaks);
        check("the pilot stays the subject", home);
        rules.Rest = 0;
        check("no cooldown follows every weapon", Director.Plan(t, 1, rules, 1).Exists(s => s.Actor == 12));
        rules.Weapons = rules.Shooters = false;
        check("both switches off films only the pilot", Director.Plan(t, 1, rules, 1).TrueForAll(s => s.Actor == 1));
        check("an unknown pilot gives no film", Director.Plan(t, 99, rules, 1).Count == 0);

        Tape old = Battle();
        foreach (Actor a in old.Actors.Values)
        {
            if (a.Kind != ActorKind.Missile) continue;
            old.Moments.Add(new Moment { Time = a.Born, Kind = MomentKind.Launch, ActorId = a.Owner, Text = a.Name });
            a.Owner = -1; a.Aims.Clear();
        }
        Director.FillIn(old);
        bool same = true;
        foreach (Actor a in t.Actors.Values) if (a.Kind == ActorKind.Missile && a.Id != 15)
            same &= old.Actors[a.Id].Owner == a.Owner && Director.TargetOf(old, old.Actors[a.Id])?.Id == a.Aims[0].Target;
        check("older recordings: targets are worked out", same);

        Miss(check);

        var file = new MemoryStream();
        var w = new TapeWriter(file, new Dictionary<string, string>());
        w.Actor(new Actor { Id = 3, Kind = ActorKind.Missile });
        w.Aim(3, 7, -1, 0); w.Aim(3, 7, 9, 0.5f); w.Finish(1);
        Actor back = TapeReader.Read(new MemoryStream(file.ToArray())).Actors[3];
        check("owner and targets are saved", back.Owner == 7 && back.Aims.Count == 2 && back.Aims[1].Target == 9);

        var random = new Random(5);
        float worst = 0; int kept = 0;
        for (int round = 0; round < 40; round++)
        {
            var thin = new Thinner(0.004f, 0.25f, 30f); var track = new Track(); var real = new List<Pose>(); Pose k; float x = 0, speed = 0;
            for (int i = 0; i < 3000; i++)
            {
                if (random.Next(200) == 0) speed = random.Next(3) == 0 ? 0 : (float)random.NextDouble() * 0.05f;
                if (random.Next(500) == 0) x += 0.02f;
                x += speed / 30;
                double h = x * 0.5;
                var p = new Pose(i / 30f, new Vec(x + (float)random.NextDouble() * 0.0004f, 0, 0), new Rot(0, (float)Math.Sin(h), 0, (float)Math.Cos(h)));
                real.Add(p);
                if (thin.Offer(p, out k)) track.Add(k);
            }
            if (thin.Finish(out k)) track.Add(k);
            foreach (Pose p in real) worst = Math.Max(worst, (track.At(p.Time).Position - p.Position).Length);
            kept += track.Count;
        }
        Console.WriteLine($"  small motions: {kept}/120000 kept, worst error {worst * 1000:F1} mm");
        check("small motions stay within 6 mm", worst < 0.006f);
    }
}
