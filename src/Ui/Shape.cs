using System;
using System.Collections.Generic;

namespace R3.Ui;

internal enum Icon
{
    Library,Record,Camera,Events,Scene,Lights,Settings,Help,Play,Pause,FrameBack,FrameNext,SkipBack,SkipForward,
    Loop,MarkIn,MarkOut,Close,Minus,Plus,Eye,Check,Support
}

internal sealed class Shape
{
    private const float Stroke=1.9f;
    private readonly List<float[]> lines=new List<float[]>();
    private readonly List<float[]> circles=new List<float[]>();
    private readonly List<float[]> fills=new List<float[]>();
    private Shape Line(params float[] points)
    {for(int i=0;i+3<points.Length;i+=2)lines.Add(new[]{points[i],points[i+1],points[i+2],points[i+3]});return this;}
    private Shape Ring(float x,float y,float r){circles.Add(new[]{x,y,r,0});return this;}
    private Shape Disc(float x,float y,float r){circles.Add(new[]{x,y,r,1});return this;}
    private Shape Fill(params float[] points){fills.Add(points);return this;}
    private Shape Arc(float x,float y,float rx,float ry,float from,float to,int steps=14)
    {
        var points=new float[(steps+1)*2];
        for(int i=0;i<=steps;i++)
        {double a=(from+(to-from)*i/steps)*Math.PI/180;points[i*2]=x+rx*(float)Math.Cos(a);points[i*2+1]=y+ry*(float)Math.Sin(a);}
        return Line(points);
    }
    internal float Distance(float x,float y)
    {
        float best=float.MaxValue;
        foreach(var l in lines)best=Math.Min(best,Segment(x,y,l[0],l[1],l[2],l[3])-Stroke*.5f);
        foreach(var c in circles)
        {float d=(float)Math.Sqrt((x-c[0])*(x-c[0])+(y-c[1])*(y-c[1]))-c[2];best=Math.Min(best,c[3]>0?d:Math.Abs(d)-Stroke*.5f);}
        foreach(var f in fills)best=Math.Min(best,Polygon(x,y,f)-.6f);
        return best;
    }
    internal static byte[] Coverage(Icon icon,int size)
    {
        var shape=Build(icon);var result=new byte[size*size];float unit=24f/size;
        for(int row=0;row<size;row++)for(int column=0;column<size;column++)
            result[row*size+column]=Alpha(shape.Distance((column+.5f)*unit,(row+.5f)*unit)/unit);
        return result;
    }
    internal static byte[] Cut(int size,float cut,float outline)
    {
        var result=new byte[size*size];float half=size*.5f;
        for(int row=0;row<size;row++)for(int column=0;column<size;column++)
        {
            float x=column+.5f-half,y=row+.5f-half;
            float d=Math.Max(Math.Max(Math.Abs(x),Math.Abs(y))-half,(Math.Abs(x+y)-(size-cut))*.70710678f);
            if(outline>0)d=Math.Abs(d+outline*.5f)-outline*.5f;
            result[row*size+column]=Alpha(d);
        }
        return result;
    }

    internal static byte[] Rounded(int size,float radius,float outline,float blur)
    {
        var result=new byte[size*size];float half=size*.5f,inset=blur;
        for(int row=0;row<size;row++)for(int column=0;column<size;column++)
        {
            float qx=Math.Abs(column+.5f-half)-(half-inset-radius),qy=Math.Abs(row+.5f-half)-(half-inset-radius);
            float ox=Math.Max(qx,0),oy=Math.Max(qy,0);
            float d=(float)Math.Sqrt(ox*ox+oy*oy)+Math.Min(Math.Max(qx,qy),0)-radius;
            if(outline>0)d=Math.Abs(d+outline*.5f)-outline*.5f;
            if(blur>0){float t=Math.Max(0,Math.Min(1,.5f-d/(2*blur)));result[row*size+column]=(byte)(255*t*t*(3-2*t));}
            else result[row*size+column]=Alpha(d);
        }
        return result;
    }
    private static byte Alpha(float distance)=>(byte)(255*Math.Max(0,Math.Min(1,.5f-distance))+.5f);
    private static float Segment(float x,float y,float ax,float ay,float bx,float by)
    {
        float vx=bx-ax,vy=by-ay,length=vx*vx+vy*vy;
        float t=length<=0?0:Math.Max(0,Math.Min(1,((x-ax)*vx+(y-ay)*vy)/length));
        float dx=x-ax-t*vx,dy=y-ay-t*vy;return (float)Math.Sqrt(dx*dx+dy*dy);
    }
    private static float Polygon(float x,float y,float[] p)
    {
        float best=float.MaxValue;bool inside=false;int count=p.Length/2;
        for(int i=0,j=count-1;i<count;j=i++)
        {
            float ax=p[i*2],ay=p[i*2+1],bx=p[j*2],by=p[j*2+1];best=Math.Min(best,Segment(x,y,ax,ay,bx,by));
            if((ay>y)!=(by>y)&&x<(bx-ax)*(y-ay)/(by-ay)+ax)inside=!inside;
        }
        return inside?-best:best;
    }
    private static Shape Build(Icon icon)
    {
        var s=new Shape();
        switch(icon)
        {
            case Icon.Library:return s.Line(3,18.5f,3,5.5f,9,5.5f,11.2f,8.2f,21,8.2f,21,18.5f,3,18.5f).Fill(10.2f,11,14.6f,13.4f,10.2f,15.8f);
            case Icon.Record:return s.Ring(12,12,8.6f).Disc(12,12,4.4f);
            case Icon.Camera:return s.Line(3,7,15,7,15,17,3,17,3,7).Fill(17.6f,12,21,9,21,15);
            case Icon.Events:return s.Line(6,3,6,21).Line(6,4.5f,18.5f,4.5f,15.5f,8.75f,18.5f,13,6,13);
            case Icon.Scene:
                s.Ring(12,12,4.1f);
                for(int i=0;i<8;i++){double a=i*Math.PI/4;float c=(float)Math.Cos(a),d=(float)Math.Sin(a);s.Line(12+7.3f*c,12+7.3f*d,12+9.6f*c,12+9.6f*d);}
                return s;
            case Icon.Lights:return s.Arc(12,9.4f,6,6,125,415,22).Line(8.6f,14.3f,9.4f,17,14.6f,17,15.4f,14.3f).Line(10.2f,20.4f,13.8f,20.4f);
            case Icon.Settings:return s.Line(3.5f,6,20.5f,6).Line(3.5f,12,20.5f,12).Line(3.5f,18,20.5f,18).Disc(15.5f,6,2.8f).Disc(8,12,2.8f).Disc(13.5f,18,2.8f);
            case Icon.Help:return s.Ring(12,12,9).Arc(12,9.6f,2.9f,2.7f,180,405,12).Line(14.05f,11.5f,12,13.6f).Disc(12,16.8f,1.25f);
            case Icon.Support:return s.Line(4,6.5f,16,6.5f,16,14.5f,13.8f,17.5f,6.2f,17.5f,4,14.5f,4,6.5f).Line(16,8.8f,19.8f,8.8f,19.8f,13,16,13).Disc(8.7f,10.6f,1.5f).Disc(11.3f,10.6f,1.5f).Fill(7.3f,11.3f,12.7f,11.3f,10,14.6f);
            case Icon.Play:return s.Fill(8,5.5f,18.5f,12,8,18.5f);
            case Icon.Pause:return s.Fill(7.4f,6,9.4f,6,9.4f,18,7.4f,18).Fill(14.6f,6,16.6f,6,16.6f,18,14.6f,18);
            case Icon.FrameBack:return s.Line(6.5f,6.5f,6.5f,17.5f).Fill(17,7,17,17,10.2f,12);
            case Icon.FrameNext:return s.Line(17.5f,6.5f,17.5f,17.5f).Fill(7,7,13.8f,12,7,17);
            case Icon.SkipBack:return s.Fill(11.4f,7,11.4f,17,4.6f,12).Fill(20,7,20,17,13.2f,12);
            case Icon.SkipForward:return s.Fill(4,7,10.8f,12,4,17).Fill(12.6f,7,19.4f,12,12.6f,17);
            case Icon.Loop:return s.Line(4.5f,12,4.5f,7.5f,18,7.5f).Fill(17,4.6f,20.6f,7.5f,17,10.4f).Line(19.5f,12,19.5f,16.5f,6,16.5f).Fill(7,13.6f,3.4f,16.5f,7,19.4f);
            case Icon.MarkIn:return s.Line(12,5,7.5f,5,7.5f,19,12,19).Fill(12.5f,9.5f,17,12,12.5f,14.5f);
            case Icon.MarkOut:return s.Line(12,5,16.5f,5,16.5f,19,12,19).Fill(11.5f,9.5f,7,12,11.5f,14.5f);
            case Icon.Close:return s.Line(6.5f,6.5f,17.5f,17.5f).Line(17.5f,6.5f,6.5f,17.5f);
            case Icon.Minus:return s.Line(6,12,18,12);
            case Icon.Plus:return s.Line(6,12,18,12).Line(12,6,12,18);
            case Icon.Eye:return s.Arc(12,15.6f,10.4f,9.6f,205,335).Arc(12,8.4f,10.4f,9.6f,25,155).Disc(12,12,2.8f);
            default:return s.Line(5.5f,12.5f,10,17,18.5f,7.5f);
        }
    }
}
