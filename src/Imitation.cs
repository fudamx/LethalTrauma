using System;
using System.Reflection;
using BepInEx.Bootstrap;
using GameNetcodeStuff;
using UnityEngine;

namespace LethalTrauma;

public sealed partial class Plugin
{
    bool searched;
    PropertyInfo? mimic,stream;
    void Discover()
    {
        searched=true;
        foreach(var info in Chainloader.PluginInfos.Values)
        {
            if(!string.Equals(info.Metadata.GUID,"qwbarch.Mirage",StringComparison.OrdinalIgnoreCase) && info.Metadata.Name!="Mirage") continue;
            var asm=Array.Find(AppDomain.CurrentDomain.GetAssemblies(),a=>a.GetName().Name=="Mirage") ?? info.Instance.GetType().Assembly;
            mimic=asm.GetType("Mirage.Unity.MimicPlayer+MimicPlayer")?.GetProperty("MimickingPlayer");
            stream=asm.GetType("Mirage.Unity.AudioStream+AudioStream")?.GetProperty("AudioSource");
            Logger.LogInfo($"Mirage {info.Metadata.Version} player={mimic!=null} audio={stream!=null}");
            break;
        }
    }

    static object? Property(EnemyAI e,PropertyInfo? property)
    {
        if(property==null) return null;
        var component=e.GetComponent(property.DeclaringType);
        if(component==null) return null;
        try { return property.GetValue(component); }
        catch(TargetInvocationException) { return null; } // Mirage may still be initializing.
    }

    void Imitate(EnemyAI enemy)
    {
        if(!searched) Discover();
        var player=Property(enemy,mimic) as PlayerControllerB;
        if(player==null && enemy is MaskedPlayerEnemy masked) player=masked.mimickingPlayer;
        var copy=enemy.GetComponent<Imitation>();
        if(player==null || field==null)
        {
            if(copy!=null) Destroy(copy);
            return;
        }
        if(copy==null) copy=enemy.gameObject.AddComponent<Imitation>();
        ulong id=player.actualClientId;
        var state=ConditionOf(player)|field.Missing(id);
        var stains=player==owner?trails.LocalStains:field.Stains(id);
        float severity=player==owner?Acoustics.Voice(state,Acoustics.Status(Body.Life.Stage,Body.Blood,Body.Life.SpO2)):field.Voice(id);
        copy.Sync(enemy,player,state,trails.scale>0?stains:0,Property(enemy,stream) as AudioSource,severity);
    }
}

internal sealed class Imitation:MonoBehaviour
{
    internal Report state;
    internal ulong stains;
    internal readonly ContactOverlay suit=new();
    PlayerControllerB? original;
    EnemyAI? actor;
    TraumaVoice? rasp;
    AudioSource? source;
    AudioClip? cough,air;
    float next;
    internal void Sync(EnemyAI enemy,PlayerControllerB p,Report flags,ulong blood,AudioSource? playback,float severity)
    {
        actor=enemy;
        if(original!=p || !p.isPlayerDead)
        {
            state=flags;
            stains=blood;
        }
        original=p;
        if(playback!=source) { Detach(); source=playback; }
        if(source==null) return;
        bool hurt=(state&(Report.Injured|Report.Loss|Report.Blood|Report.LowAir|Report.Down))!=0 || severity>0;
        if(!hurt) { Detach(); return; }
        if(rasp==null) rasp=source.gameObject.AddComponent<TraumaVoice>();
        rasp.Filter.Severity=Mathf.Clamp(Mathf.Max(.55f,severity)*Plugin.InhaleGain,0,.92f);
        if(!source.isPlaying || Time.time<next || Plugin.InhaleGain<=0) return;
        bool coughing=(state&(Report.Lung|Report.Heavy))!=0;
        ref var clip=ref (coughing?ref cough:ref air);
        if(clip==null)
        {
            var samples=BreathSound.Airflow(coughing?Breath.Cough:Breath.Pant,.85f);
            clip=AudioClip.Create("LT imitation",samples.Length,1,BreathSound.Rate,false);
            clip.SetData(samples,0);
        }
        source.PlayOneShot(clip,.23f*Plugin.InhaleGain);
        next=Time.time+(coughing?7:4);
    }
    void Detach()
    {
        if(rasp!=null){rasp.Filter.Severity=0;Destroy(rasp);}
        rasp=null;
    }
    void Update()
    {
        if(actor==null || actor.isEnemyDead || Plugin.Instance==null) Destroy(this);
    }
    void OnDestroy()
    {
        Detach();
        suit.Close();
        if(cough!=null) Destroy(cough);
        if(air!=null) Destroy(air);
    }
}

internal sealed partial class Rig
{
    void MaskMimics()
    {
        if(RoundManager.Instance==null) return;
        foreach(var enemy in RoundManager.Instance.SpawnedEnemies)
        {
            if(enemy is not MaskedPlayerEnemy m || m==null || m.isEnemyDead || !m.TryGetComponent<Imitation>(out var copy)) continue;
            var loss=copy.state&Report.Loss;
            var animator=m.creatureAnimator;
            Mask(m.rendererLOD0,animator,loss);
            Mask(m.rendererLOD1,animator,loss);
            Mask(m.rendererLOD2,animator,loss);
            var skin=m.rendererLOD0;
            if(skin==null || !skin.enabled || !skin.gameObject.activeInHierarchy) copy.suit.Hide();
            else copy.suit.ShowSkin(m.transform,animator,skin,copy.stains,loss);
            if((copy.state&(Report.Leg|Report.LostLegs))==0 || animator==null || m.agent==null) continue;
            var hip=skin!=null?skin.rootBone:null;
            if(hip==null || hip==m.transform || m.transform.IsChildOf(hip)) continue;
            Save(hip);
            float stride=Mathf.Max(0,Mathf.Sin(Time.time*7))*Mathf.Clamp01(m.agent.velocity.magnitude);
            hip.position-=Vector3.up*(stride*.105f);
            hip.rotation=Quaternion.AngleAxis(stride*((copy.state&Report.LostRightLeg)!=0?8:-8),m.transform.forward)*hip.rotation;
        }
    }
}
