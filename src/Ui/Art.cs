using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace R3.Ui;

internal static class Art
{
    private const float PanelRadius=24;
    private static readonly Dictionary<Icon,Sprite> icons=new Dictionary<Icon,Sprite>();
    private static Sprite panel,outline,shadow;
    internal static Sprite Icon(Icon icon)
    {
        if(!icons.TryGetValue(icon,out var sprite)||sprite==null)icons[icon]=sprite=Make("icon "+icon,Shape.Coverage(icon,96),96,0);
        return sprite;
    }
    internal static void Round(Image image,float radius)
    {
        if(panel==null)panel=Make("panel",Shape.Cut(64,PanelRadius,0),64,28);
        Slice(image,panel,radius);
    }
    internal static void Outline(Image image,float radius)
    {
        if(outline==null)outline=Make("outline",Shape.Cut(64,PanelRadius,2.4f),64,28);
        Slice(image,outline,radius);image.fillCenter=false;
    }
    internal static void Shadow(Image image)
    {
        if(shadow==null)shadow=Make("shadow",Shape.Rounded(96,20,0,24),96,46);
        image.sprite=shadow;image.type=Image.Type.Sliced;image.fillCenter=false;
    }
    private static void Slice(Image image,Sprite sprite,float radius)
    {image.sprite=sprite;image.type=Image.Type.Sliced;image.pixelsPerUnitMultiplier=PanelRadius/Mathf.Max(1,radius);}
    private static Sprite Make(string name,byte[] alpha,int size,float border)
    {
        var texture=new Texture2D(size,size,TextureFormat.RGBA32,border<=0){name="R3PLAY "+name,wrapMode=TextureWrapMode.Clamp,
            filterMode=border<=0?FilterMode.Trilinear:FilterMode.Bilinear,hideFlags=HideFlags.HideAndDontSave};
        var pixels=new Color32[size*size];
        for(int row=0;row<size;row++)for(int column=0;column<size;column++)
            pixels[(size-1-row)*size+column]=new Color32(255,255,255,alpha[row*size+column]);
        texture.SetPixels32(pixels);texture.Apply(true,true);
        var sprite=Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,Vector4.one*border);
        sprite.name=texture.name;sprite.hideFlags=HideFlags.HideAndDontSave;return sprite;
    }
}
