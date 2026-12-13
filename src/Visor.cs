using UnityEngine;
using GameNetcodeStuff;
using TMPro;
using Object=UnityEngine.Object;
namespace LethalTrauma;
internal static partial class Visor
{
    static TextMeshProUGUI? line;
    static GameObject? proxy;
    static SkinnedMeshRenderer? suit;
    internal static bool Visible {get;private set;}
    internal static bool Submerged(PlayerControllerB p)=>p.isUnderwater && HUDManager.Instance!=null && HUDManager.Instance.setUnderwaterFilter;
    internal static void Hide()
    {
        Visible=false;
        if(line!=null) line.enabled=false;
        if(suit!=null) suit.enabled=false;
    }
    internal static void Close()
    {
        Hide();
        EndMenu();
        if(window!=null) Object.Destroy(window.gameObject);
        board=null; stock=null; ui=null; failed=false;
        if(line!=null) Object.Destroy(line.gameObject);
        if(proxy!=null) Object.Destroy(proxy);
    }
    internal static void Show(TraumaState b,string message,string inhale,string blink)
    {
        var hud=HUDManager.Instance;
        if(hud==null || hud.chatText==null || hud.chatText.canvas==null) return;
        var source=hud.chatText;
        var meter=GameNetworkManager.Instance?.localPlayerController?.sprintMeterUI;
        var corner=source.canvas.rootCanvas.transform.Find("IngamePlayerHUD/TopLeftCorner");
        var root=corner!=null?corner:source.canvas.transform;
        if(line==null || line.transform.parent!=root)
        {
            if(line!=null) Object.Destroy(line.gameObject);
            var obj=new GameObject("LT vitals",typeof(RectTransform));
            obj.layer=root.gameObject.layer;
            obj.transform.SetParent(root,false);
            line=obj.AddComponent<TextMeshProUGUI>();
            line.font=source.font;
            line.fontSharedMaterial=source.fontSharedMaterial;
            line.raycastTarget=false;
            line.enableWordWrapping=false;
            line.richText=false;
            line.alignment=TextAlignmentOptions.TopLeft;
        }
        var rect=line.rectTransform;
        rect.pivot=new Vector2(0,1);
        rect.anchorMin=rect.anchorMax=new Vector2(0,1);
        rect.localRotation=Quaternion.identity;
        var canvas=(RectTransform)source.canvas.rootCanvas.transform;
        var position=new Vector3(46f,-204f,-13f);
        if(meter!=null && meter.transform.parent==root)
        {
            var gauge=meter.rectTransform;
            var middle=root.InverseTransformPoint(gauge.TransformPoint(gauge.rect.center));
            float radius=gauge.rect.height*Mathf.Abs(gauge.localScale.y)*.5f;
            var bounds=((RectTransform)root).rect;
            position=new Vector3(middle.x-bounds.xMin-radius*1.14f,
                middle.y-bounds.yMax-radius-8f,middle.z);
        }
        else if(corner==null) position=new Vector3(canvas.rect.width*.052f,-canvas.rect.height*.375f,0f);
        rect.anchoredPosition3D=position;
        rect.sizeDelta=new Vector2(canvas.rect.width*.43f,canvas.rect.height*.14f);
        line.enabled=true;
        line.fontSize=canvas.rect.height*.019f;
        line.color=b.Life.Air<.25f || b.Bleeding>0 ? new Color32(255,73,30,222):new Color32(255,132,48,192);
        var hint=b.Treatment!=Care.None ? PanelLayout.ActionName(b.Treatment)+" "+(int)(100*b.Progress)+"%" :
            message!="" ? message : b.Bleeding>0 ? "Bleeding" : "";
        if(b.Life.Pulse>=100 && hint=="") hint=$"Pulse {Mathf.RoundToInt(b.Life.Pulse)} BPM";
        line.text=$"Air {Mathf.CeilToInt(100*b.Life.Air)}% [{inhale}]    Blink {b.Life.NextBlink:0.0}s [{blink}]\n{hint}";
        Visible=true;
    }
    internal static void Body(PlayerControllerB p)
    {
        var original=p.thisPlayerModel;
        if(original==null || original.sharedMesh==null) return;
        if(Rig.External(original)) return;
        if(proxy==null)
        {
            proxy=new GameObject("LT external suit");
            suit=proxy.AddComponent<SkinnedMeshRenderer>();
            suit.updateWhenOffscreen=true;
        }
        var t=proxy.transform;
        t.SetPositionAndRotation(original.transform.position,original.transform.rotation);
        t.localScale=original.transform.lossyScale;
        suit!.sharedMesh=original.sharedMesh;
        suit.rootBone=original.rootBone;
        suit.bones=original.bones;
        suit.sharedMaterials=original.sharedMaterials;
        suit.localBounds=new Bounds(Vector3.zero,Vector3.one*12f);
        suit.enabled=true;
    }
}
