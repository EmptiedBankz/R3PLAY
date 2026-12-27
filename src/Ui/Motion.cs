using System;

namespace R3.Ui;

internal static class Motion
{
    internal static readonly string[] Modes={"Smooth","Quick","Off"};
    internal static string Mode="Smooth";
    internal static string Normal(string value)
    {
        foreach(string mode in Modes)if(string.Equals(mode,value,StringComparison.OrdinalIgnoreCase))return mode;
        return "Smooth";
    }
    internal static float Length(float seconds)=>Mode=="Off"?0:Mode=="Quick"?seconds*.5f:seconds;
    internal static float EaseOut(float t)
    {t=Clamp(t);float rest=1-t;return 1-rest*rest*rest;}
    internal static float Approach(float current,float target,float delta,float seconds)
    {
        if(float.IsNaN(current)||float.IsInfinity(current))return target;
        seconds=Length(seconds);if(seconds<=0)return target;
        if(!(delta>0))return current;
        float next=current+(target-current)*(1-(float)Math.Exp(-5*delta/seconds));
        return Math.Abs(target-next)<=.001f*Math.Max(1,Math.Abs(target))?target:next;
    }
    internal static float Progress(float elapsed,float seconds)
    {seconds=Length(seconds);return seconds<=0?1:EaseOut(elapsed/seconds);}
    private static float Clamp(float t)=>float.IsNaN(t)?1:Math.Max(0,Math.Min(1,t));
}
