using UnityEngine;
using UnityEngine.UI;
using TMPro;
using GameNetcodeStuff;
using System.Collections.Generic;
namespace LethalTrauma;

internal static partial class Visor
{
    static RectTransform? window,stock;
    static Board? board;
    static Camera? ui;
    static bool bag,failed;
    internal static bool MenuVisible {get;private set;}
    internal static void EndMenu()
    {
        MenuVisible=false;
        if(window!=null && window.gameObject.activeSelf) window.gameObject.SetActive(false);
    }
    internal static void Pointer(Vector2 position,ref int x,ref int y)
    {
        if(!MenuVisible || !bag || window==null || ui==null || Screen.width<=0 || Screen.height<=0) return;
        var ray=ui.ViewportPointToRay(new Vector3(position.x/Screen.width,position.y/Screen.height,0));
        if(!new Plane(window.forward,window.position).Raycast(ray,out var distance)) return;
        var q=window.InverseTransformPoint(ray.GetPoint(distance));
        x=Mathf.FloorToInt(q.x+CaseMenu.Width*.5f);
        y=Mathf.FloorToInt(CaseMenu.Height*.5f-q.y);
    }
    internal static void Menu(TraumaState b,PlayerControllerB p,CaseMenu menu,string key)
    {
        MenuVisible=false;
        var hud=HUDManager.Instance;
        if(failed || hud==null || hud.chatText==null || hud.chatText.canvas==null) {EndMenu();return;}
        try
        {
            var canvas=hud.chatText.canvas.rootCanvas;
            ui=canvas.worldCamera!=null?canvas.worldCamera:hud.UICamera;
            if(ui==null || !ui.isActiveAndEnabled || !canvas.isActiveAndEnabled) {EndMenu();return;}
            if(stock==null || !stock.IsChildOf(canvas.transform))
                stock=canvas.transform.Find("IngamePlayerHUD/BeltBagUI") as RectTransform;
            if(stock==null || !stock.parent.gameObject.activeInHierarchy ||
                (ui.cullingMask & (1<<stock.gameObject.layer))==0) {EndMenu();return;}
            if(window==null || window.parent!=stock.parent)
            {
                if(window!=null) Object.Destroy(window.gameObject);
                var obj=new GameObject("LT medical panel",typeof(RectTransform));
                obj.layer=stock.gameObject.layer;
                window=(RectTransform)obj.transform;
                window.SetParent(stock.parent,false);
                window.anchorMin=window.anchorMax=window.pivot=Vector2.one*.5f;
                board=new Board(window,hud.chatText,stock);
                Debug.Log("[LT HUD] Attached to IngamePlayerHUD beside BeltBagUI");
            }
            bag=menu.Open;
            window.gameObject.SetActive(true);
            if(window.GetSiblingIndex()!=stock.parent.childCount-1) window.SetAsLastSibling();
            window.sizeDelta=bag?new Vector2(CaseMenu.Width,CaseMenu.Height):new Vector2(PanelLayout.Width,PanelLayout.Height);
            // Use the resting pose, even if the native bag's closing animation has zeroed its scale.
            window.anchoredPosition3D=new Vector3(3.1f,1f,45f);
            window.localRotation=Quaternion.Euler(8.1f,0,0);
            var parent=(RectTransform)stock.parent;
            float scale=Mathf.Min(bag?.46f:.64f,Mathf.Min(parent.rect.width*.88f/window.rect.width,parent.rect.height*.8f/window.rect.height));
            window.localScale=Vector3.one*scale;
            var centre=ui.WorldToViewportPoint(window.position);
            if(scale<=0 || centre.z<=ui.nearClipPlane || centre.z>=ui.farClipPlane ||
                centre.x<.2f || centre.x>.8f || centre.y<.2f || centre.y>.8f || !window.gameObject.activeInHierarchy ||
                window.lossyScale.x<.000001f) {EndMenu();return;}
            board!.Paint(b,p,menu,key);
            MenuVisible=true;
        }
        catch(System.Exception ex)
        {
            failed=true;
            Debug.LogWarning("[LT HUD] Using overlay: "+ex.Message);
            EndMenu();
        }
    }
}
internal sealed class Board:PanelLayout
{
    readonly RectTransform root;
    readonly TextMeshProUGUI face;
    readonly List<Image> images=new();
    readonly List<TextMeshProUGUI> texts=new();
    int boxes,labels;
    readonly Image? panel,background,slot,exit;
    internal Board(RectTransform r,TextMeshProUGUI f,RectTransform stock)
    {
        root=r;face=f;
        panel=stock.GetComponent<Image>();
        background=stock.Find("BGPanel")?.GetComponent<Image>();
        slot=stock.Find("Buttons/Slots/Slot0 (1)")?.GetComponent<Image>();
        exit=stock.Find("Buttons/ExitButton")?.GetComponent<Image>();
    }
    void Style(Image source,int x,int y,int w,int h,bool hover=false)
    {
        var image=Next(images,boxes++,x,y,w,h);
        image.sprite=source.sprite;
        image.material=source.material;
        image.type=source.type;
        image.color=hover?new Color32(205,196,255,255):source.color;
    }
    T Next<T>(List<T> list,int i,int x,int y,int w,int h) where T:Graphic
    {
        if(i==list.Count)
        {
            var obj=new GameObject("LT",typeof(RectTransform));
            obj.layer=root.gameObject.layer;
            obj.transform.SetParent(root,false);
            var g=obj.AddComponent<T>();g.raycastTarget=false;list.Add(g);
        }
        var a=list[i];a.enabled=true;

        var t=a.rectTransform;
        t.anchorMin=t.anchorMax=t.pivot=new Vector2(0,1);
        t.anchoredPosition=new Vector2(x,-y);t.sizeDelta=new Vector2(w,h);
        if(t.GetSiblingIndex()!=boxes+labels-1) t.SetSiblingIndex(boxes+labels-1);return a;
    }
    static Color32 Tint(uint c,byte a=255)=>new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,a);
    Image Flat(int x,int y,int w,int h)
    {
        var image=Next(images,boxes++,x,y,w,h);
        image.sprite=null;image.material=null;image.type=Image.Type.Simple;
        return image;
    }
    protected override void Box(int x,int y,int w,int h,uint color)
    {
        if(w<=0)return;
        Flat(x,y,w,h).color=Tint(color,color==Ink?(byte)150:color==Card?(byte)105:(byte)239);
    }
    protected override void Label(int x,int y,int w,int size,string text,uint color,bool bold=false,bool right=false)
    {
        var t=Next(texts,labels++,x,y,w,size+10);
        t.font=face.font;t.fontSharedMaterial=face.fontSharedMaterial;t.fontSize=size;
        t.enableWordWrapping=false;t.enableAutoSizing=true;t.fontSizeMin=9;t.fontSizeMax=size;
        t.color=Tint(color);t.alignment=right?TextAlignmentOptions.MidlineRight:TextAlignmentOptions.MidlineLeft;t.text=text;
    }
    void Frame(int x,int y,int w,int h,uint c,byte alpha)
    {
        Flat(x,y,w,h).color=Tint(c,alpha);
        Box(x,y,w,2,c);Box(x,y+h-2,w,2,c);Box(x,y,2,h,c);Box(x+w-2,y,2,h,c);
    }
    internal void Paint(TraumaState b,PlayerControllerB p,CaseMenu m,string key)
    {
        boxes=labels=0;
        if(!m.Open) Full(b,p.health,p.isInHangarShipRoom&&!p.isInsideFactory,key);
        else
        {
            const uint blue=0x251958;
            if(panel!=null && background!=null && (panel.sprite!=null || background.sprite!=null))
            {
                Style(panel,0,0,420,424);
                Style(background,0,0,420,424);
            }
            else Frame(0,0,420,424,blue,74);
            if(exit!=null && exit.sprite!=null) Style(exit,371,8,40,40,m.OverClose);
            else { Frame(371,8,40,40,m.OverClose?0xD6CEFFu:blue,36); Label(381,8,32,28,"X",blue); }
            for(int i=0;i<4;i++)
            {
                int x=CaseMenu.Left(i),y=CaseMenu.Top(i);
                if(slot!=null && slot.sprite!=null)
                {
                    Style(slot,x,y,112,112,m.Hover==i);
                    if(b.Kit.Selected==i) Box(x+12,y+106,88,3,0xC2B4FF);
                }
                else Frame(x,y,112,112,m.Hover==i?0xD6CEFFu:blue,b.Kit.Selected==i?(byte)80:(byte)30);
                if(m.Drag!=i && b.Kit[i]!=Supply.Empty) RenderItem(b.Kit[i],x+56,y+56);
            }
            if(m.Drag>=0) RenderItem(b.Kit[m.Drag],m.MouseX,m.MouseY);
        }
        for(int i=boxes;i<images.Count;i++)images[i].enabled=false;
        for(int i=labels;i<texts.Count;i++)texts[i].enabled=false;
    }

    void RenderItem(Supply kind,int x,int y)
    {
        var icon=Next(images,boxes++,x-51,y-51,102,102);
        icon.material=null;icon.type=Image.Type.Simple;
        icon.sprite=SupplyImages.Get(kind);
        icon.color=Color.white;
    }
}

internal static class SupplyImages
{
    static Sprite? bandage,splint;
    static readonly Dictionary<Supply,Sprite> medical=new();
    static Sprite Device(Supply kind)
    {
        if(medical.TryGetValue(kind,out var image)) return image;
        var tex=new Texture2D(64,64,TextureFormat.RGBA32,false);
        for(int i=0;i<64;i++)
        for(int j=0;j<64;j++)
        {
            int x=Mathf.Abs(i-32),y=j-32,rgb=0;
            if(kind==Supply.Oxygen)
            {
                if(x*x*2+(y-6)*(y-6)<440) rgb=x*x*2+(y-6)*(y-6)<290?0xB8DAD6:0x29978B;
                if(x<7 && y< -8 && y> -26) rgb=y< -19?0xE2B742:0x283734;
            }
            else if(kind==Supply.Relief && x<14 && Mathf.Abs(y)<24)
                rgb=y>15?0xEEEECC:Mathf.Abs(y)<11?(x<2 || Mathf.Abs(y)<2?0xB22D21:0xE6DFCA):0xDC7832;
            else if(kind==Supply.Tank && ((x<12 && Mathf.Abs(y)<23) || (x<5 && y>=23 && y<28)))
                rgb=y>20?0xB49149:Mathf.Abs(y)<5?0xF5F5E9:0x358D99;
            else if(kind==Supply.Pressure && x<22 && Mathf.Abs(y)<15)
                rgb=x<8?0x6B2837:Mathf.Abs(y)>11?0x5D6140:0xB7B59B;
            else if((kind==Supply.Prosthetic || kind==Supply.Bionic) && x<12 && Mathf.Abs(y)<28)
                rgb=Mathf.Abs(y)>18?(kind==Supply.Bionic?0x45DFEF:0xDF892C):x>6?0xB3BDCA:0x293340;
            else if(kind==Supply.Epinephrine && x<6 && Mathf.Abs(y)<27)
                rgb=y>17?0x31679F:y< -16?0xDD4823:Mathf.Abs(y)<9?0xF5EFDF:0xE9AF29;
            else if(kind==Supply.BloodBag && x<15 && Mathf.Abs(y)<22)
                rgb=Mathf.Abs(y)>18 || x>=12?0xCBD9D7:Mathf.Abs(y)<6 && x<8?0xEAE6D3:0x922D39;
            else if(kind==Supply.Stretcher && ((x<13 && Mathf.Abs(y)<21)||(x>=13 && x<17 && Mathf.Abs(y)<29)))
                rgb=x>=13?0xB5C4C9:Mathf.Abs(Mathf.Abs(y)-11)<3?0x333333:0xDB812D;
            else if(kind==Supply.Scanner && x<25 && Mathf.Abs(y)<22)
                rgb=x>20 || Mathf.Abs(y)>17?0x438AA0:x<3 || Mathf.Abs(y)<3?0xF4EEE0:0x12202B;
            else if(kind==Supply.Monitor && x<26 && Mathf.Abs(y)<20)
                rgb=x<22 && Mathf.Abs(y-3)<13?(Mathf.Abs(y-3-(x<3?7:0))<2?0x56DB79:0x112225):0xDEB642;
            tex.SetPixel(i,j,new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,(byte)(rgb==0?0:255)));
        }
        tex.Apply();
        return medical[kind]=Sprite.Create(tex,new Rect(0,0,64,64),Vector2.one*.5f);
    }
    internal static Sprite Get(Supply kind)
    {
        if(kind>=Supply.Oxygen) return Device(kind);
        ref Sprite? sprite=ref (kind==Supply.Bandage?ref bandage:ref splint);
        if(sprite!=null) return sprite;
        using var stream=typeof(SupplyImages).Assembly.GetManifestResourceStream("LethalTrauma."+kind+".png")!;
        using var buffer=new System.IO.MemoryStream();
        stream.CopyTo(buffer);
        var texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
        ImageConversion.LoadImage(texture,buffer.ToArray(),true);
        texture.wrapMode=TextureWrapMode.Clamp;
        sprite=Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
        return sprite;
    }
}
