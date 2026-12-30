using System;
using System.Collections.Generic;
using System.IO;
using R3.Core;

static class DetailTests
{
    static bool Near(float a, float b, float e = 0.001f) => Math.Abs(a - b) <= e;

    internal static void Run(Action<string, bool> check)
    {
        var l = new Levels();
        check("empty level gives the fallback", l.At(3, 7) == 7);
        l.Add(1, 10); l.Add(1.2f, 20); l.Add(9, 50); l.Add(8, 99);
        check("level blends quick changes and holds gaps", l.At(0.5f, 7) == 7 && Near(l.At(1.1f), 15, 0.01f) && l.At(5) == 20 && l.At(9) == 50 && l.At(99) == 50 && l.Count == 3);

        var road = new Track();
        road.Add(new Pose(0, new Vec(0, 5, 0), Rot.Identity, NodeState.Active)); road.Add(new Pose(10, new Vec(0, 5, 100), Rot.Identity, NodeState.Active));
        road.Add(new Pose(20, new Vec(0, 5, 60), Rot.Identity, NodeState.Active)); road.Add(new Pose(21, new Vec(0, 5, 960), Rot.Identity, NodeState.Active));
        road.Add(new Pose(31, new Vec(0, -95, 960), Rot.Identity, NodeState.Active));
        var meter = new Odometer(road, 30);
        check("wheels roll with the distance driven", Near((float)meter.At(5), 50) && Near((float)meter.At(10), 100) && Near(meter.Speed(5), 10));
        check("wheels turn back in reverse", Near((float)meter.At(20), 60) && Near(meter.Speed(15), -4));
        check("being carried or falling does not roll", Near((float)meter.At(25), 60) && Near((float)meter.At(99), 60) && new Odometer(new Track(), 30).At(3) == 0);
        var spots = new List<Hearth.Spot>();
        for (int i = 0; i < 300; i++) spots.Add(new Hearth.Spot { Fire = new Fire { Id = i, Time = i }, Distance = 500 + i, Lit = i < 90 });
        spots.Add(new Hearth.Spot { Fire = new Fire { Id = 900, Time = 999 }, Distance = 1200 });
        spots.Add(new Hearth.Spot { Fire = new Fire { Id = 901, Time = 5 }, Distance = 30 });
        Hearth.Choose(spots, 1000, 90);
        check("a new crash is shown even with hundreds of old fires", spots.Count == 90 && spots.Exists(s => s.Fire.Id == 900));
        check("the nearest fire comes first, far old ones go", spots[0].Fire.Id == 901 && !spots.Exists(s => s.Fire.Id == 299));
        var file = new MemoryStream();
        var w = new TapeWriter(file, new Dictionary<string, string>());
        w.Actor(new Actor { Id = 3, Model = "jet", Born = 0 });
        w.Level(3, Channel.Rpm, 1, 0.5f); w.Level(3, Channel.Wear + 40000, 2, 35); w.Level(99, 0, 2, 1);
        w.Words(3, 1, "AAM\n4"); w.Words(3, 5, "Gun\n200");
        w.Burst(3, new Burst { Node = 6, Start = 8, End = 9 }); w.Burst(3, new Burst { Node = 6, Start = 4, End = 5 });
        w.Extra(3, new Extra { Node = 12, Index = 2, Kind = ExtraKind.Canopy, Model = "truck" });
        w.Fire(new Fire { Id = 1, Time = 3, Name = "fire|smoke", Actor = 3, Node = 4, Position = new Vec(1, 2, 3) });
        w.Fire(new Fire { Id = 2, Time = 4, Name = "b" });
        w.FireLoose(1, 6, new Vec(100, 0, 5)); w.FireEnd(1, 20); w.FireEnd(77, 20);
        w.Pop(new Pop { Time = 6, Kind = PopKind.Wreck, Name = "truck", Position = new Vec(4, 5, 6), Rotation = new Rot(0, 1, 0, 0) });
        w.Ruin(new Ruin { Time = 7, Key = "map:Hangar 1", Model = "", Position = new Vec(7, 0, 0) }); w.Ruin(new Ruin { Time = 9, Standing = true, Key = "map:Hangar 1" });
        w.Decoy(new Decoy { Time = 2, Name = "flare", Position = new Vec(0, 500, 0), Velocity = new Vec(0, 0, 200) });
        w.Watch(new Watch { Time = 1, Actor = 3 }); w.Watch(new Watch { Time = 9, Actor = 8 });
        w.Finish(30);
        Tape t = TapeReader.Read(new MemoryStream(file.ToArray()));
        Actor a = t.Actors[3];
        check("watched unit by time", t.WatchedAt(0) == 3 && t.WatchedAt(8) == 3 && t.WatchedAt(9) == 8 && new Tape().WatchedAt(5) == -1);
        check("levels kept", t.Version == 5 && a.Level(Channel.Rpm, 2, 0) == 0.5f && a.Level(Channel.Wear + 40000, 3, 100) == 35 && a.Level(Channel.Fuel, 3, 0.7f) == 0.7f);
        check("wear before damage is whole", a.Level(Channel.Wear + 40000, 1.5f, 100) == 100);
        check("words by time", a.WordsAt(0) == null && a.WordsAt(3) == "AAM\n4" && a.WordsAt(50) == "Gun\n200");
        check("bursts in order", a.Bursts.Count == 2 && a.Bursts[0].Start == 4 && a.Bursts[1].Node == 6);
        check("extras kept", a.Extras.Count == 1 && a.Extras[0].Kind == ExtraKind.Canopy && a.Extras[0].Index == 2 && a.Extras[0].Model == "truck");
        check("fires kept", t.Fires.Count == 2 && t.Fires[0].Loose == 6 && t.Fires[0].Rest.X == 100 && t.Fires[0].Node == 4 && t.Fires[0].Burning(10) && !t.Fires[0].Burning(20)
            && !t.Fires[0].Burning(2) && t.Fires[1].Burning(999) && t.Fires[1].Actor == -1);
        check("wrecks and ruins kept", t.Pops[0].Kind == PopKind.Wreck && Near(t.Pops[0].Rotation.Y, 1) && !t.Ruins[0].Standing && t.Ruins[1].Standing && t.Ruins[0].Key == "map:Hangar 1");
        check("flares kept", t.Decoys[0].Velocity.Z == 200 && t.Decoys[0].Name == "flare");
        foreach (byte version in new byte[] { 1, 2, 3, 4 })
        {
            var old = new MemoryStream();
            var ow = new TapeWriter(old, new Dictionary<string, string> { ["map"] = "m" });
            ow.Actor(new Actor { Id = 1, Model = "jet" }); ow.Body(1, new Pose(1, default, Rot.Identity)); ow.Finish(5);
            byte[] bytes = old.ToArray(); bytes[6] = version;
            Tape read = TapeReader.Read(new MemoryStream(bytes));
            check("version " + version + " still opens", read.Version == version && read.Actors.Count == 1 && !read.Cut && read.Fires.Count == 0);
        }

        foreach (byte version in new byte[] { 4, 5 })
        {
            var crowd = new MemoryStream();
            var cw = new TapeWriter(crowd, new Dictionary<string, string>());
            void Plane(int id, string name, bool own, float born, ActorKind kind = ActorKind.Aircraft)
            { cw.Actor(new Actor { Id = id, Kind = kind, Name = name, Own = own, Born = born }); cw.Body(id, new Pose(born, default, Rot.Identity)); }
            Plane(1, "Zed [Jet]", false, 0); Plane(2, "Me [Jet]", true, 0); Plane(3, "Jet", false, 0); Plane(4, "Truck", false, 0, ActorKind.Vehicle);
            Plane(5, "Zed [Heli]", false, 20); Plane(6, "Jet", false, 0);
            cw.Gone(1, 10);
            if (version == 5) { cw.Pilot(1, "Zed [Jet]"); cw.Pilot(5, "Zed [Heli]"); cw.Pilot(6, "al [Jet]"); }
            cw.Finish(30);
            byte[] raw = crowd.ToArray(); raw[6] = version;
            Tape c = TapeReader.Read(new MemoryStream(raw));
            check("players only, self first (" + version + ")", string.Join(",", c.Players()) == (version == 5 ? "Me,al,Zed" : "Me,Zed"));
            check("player keeps being found (" + version + ")", c.PlaneOf("Zed", 5).Id == 1 && c.PlaneOf("Zed", 15).Id == 5 && c.PlaneOf("Zed", 25).Id == 5 && c.PlaneOf("Jet", 5) == null);
        }

        var drop = new Fall(new Vec(0, 1000, 0), default, 0, default, 5);
        check("falls like a stone without air", Near(drop.At(4).Y, 1000 - 4.905f * 16, 1f) && !drop.Landed);
        var flare = new Fall(new Vec(0, 1000, 0), new Vec(0, 0, 250), 0.02f, new Vec(3, 0, 0), 8);
        check("a flare brakes hard, then drifts with the wind", flare.Speed(0) > 180 && flare.Speed(4) < 40 && flare.At(8).X > 3 && flare.At(8).Y < 1000 && flare.At(8).Finite);
        check("heavy drag stays steady", new Fall(default, new Vec(900, 0, 0), 5, default, 5).At(5).Finite);
        check("holds after its life", (flare.At(50) - flare.At(8)).Length < 1f && (flare.At(-3) - flare.At(0)).Length == 0);
        var land = new Fall(new Vec(0, 50, 0), default, 0, default, 10, (f, to) => to.Y < 0 ? new Vec(to.X, 0, to.Z) : (Vec?)null);
        check("stops on the ground", land.Landed && land.At(9).Y == 0);

        var set = new LampSet();
        set.Lamps.Add(new Lamp { On = false, Actor = 5, Position = new Vec(1.5f, 2, -3), Strength = 2.5f, Reach = 44, Width = 30, Warmth = 0.2f });
        for (int i = 0; i < 12; i++) set.Lamps.Add(new Lamp());
        LampSet back = LampSet.Load(set.Save());
        check("lights save and load", back.Lamps.Count == LampSet.Most && !back.Lamps[0].On && back.Lamps[0].Actor == 5 && back.Lamps[0].Position.Z == -3 && back.Lamps[0].Strength == 2.5f && back.Lamps[1].On);
        check("bad light file is empty", LampSet.Load(null).Lamps.Count == 0 && LampSet.Load("junk").Lamps.Count == 0 && LampSet.Load("R3LIGHT 1\n1 2 NaN").Lamps.Count == 0);
    }
}
