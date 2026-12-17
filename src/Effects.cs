using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalTrauma;

internal sealed class Effects
{
    bool wasDown, wasOrbit;
    internal static bool mutedByUser;
    private AudioLowPassFilter? lowPass;
    bool ownsLowPass,originalEnabled;
    float originalCutoff;

    // HUDManager animates the same component underwater. Let it see its own
    // unmodified cutoff, then combine the two effects without feedback.
    internal void RestoreListener()
    {
        if(lowPass==null || ownsLowPass) return;
        lowPass.cutoffFrequency=originalCutoff;
        lowPass.enabled=originalEnabled;
    }

    internal void ApplyListener(bool capture)
    {
        if(lowPass==null || hearingMix<=0) return;
        if(capture)
        {
            originalEnabled=!ownsLowPass && lowPass.enabled;
            originalCutoff=lowPass.cutoffFrequency;
        }
        float cutoff=RecoveryRules.Cutoff(hearingMix);
        lowPass.cutoffFrequency=originalEnabled?Mathf.Min(originalCutoff,cutoff):cutoff;
        lowPass.enabled=true;
    }
    readonly Dictionary<PlayerControllerB,AudioSource> mouths=new();
    internal static void Fall(Vector3 position)
    {
        SoundBank.At("Fall",position,.74f*Plugin.InhaleGain,.22f);
    }
    public static void Whisper(PlayerControllerB player,int data)
    {
        if(player==null || player.isPlayerDead || RoundManager.Instance==null) return;
        var origin=player.playerEye!=null?player.playerEye.position:player.transform.position+Vector3.up;
        float force=BreathEvent.Force(data);
        RoundManager.Instance.PlayAudibleNoise(origin,1.4f+force*6,.05f+.34f*force,0,
            player.isInHangarShipRoom && StartOfRound.Instance.hangarDoorsClosed,0);
    }

    internal void Respire(PlayerControllerB p,int data,bool local,float pressure=-1)
    {
        var kind=BreathEvent.Kind(data);
        if(!local)
        {
            RespiratoryRig.Receive(p,data);
            if(kind<Breath.Hold && !Acoustics.Audible(data,pressure>0)) return;
        }
        mouths.TryGetValue(p,out var source);
        if(kind>=Breath.Hold || Plugin.InhaleGain<=0)
        {
            if(source!=null) source.Stop();
            return;
        }
        var anchor=p.playerEye!=null?p.playerEye:p.gameplayCamera.transform;
        if(source==null || source.transform.parent!=anchor)
        {
            if(source!=null) Object.Destroy(source.gameObject);
            var go=new GameObject("LT mouth");
            go.transform.SetParent(anchor,false);
            go.transform.localPosition=new Vector3(0,-.09f,.055f);
            source=mouths[p]=go.AddComponent<AudioSource>();
            source.playOnAwake=false;
            source.spatialBlend=local?0:1;
            source.bypassListenerEffects=local;
            source.dopplerLevel=0;
            source.minDistance=1;
            source.rolloffMode=AudioRolloffMode.Linear;
            go.AddComponent<AudioLowPassFilter>().enabled=false;
        }
        source.Stop();
        float effort=BreathEvent.Force(data);
        var clip=SoundBank.Pick(BreathSound.Cue(kind));
        if(clip==null) return;
        var listener=StartOfRound.Instance.audioListener;
        bool blocked=!local && listener!=null && Physics.Linecast(source.transform.position,listener.transform.position,
            StartOfRound.Instance.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore);
        var filter=source.GetComponent<AudioLowPassFilter>();
        filter.enabled=local || blocked;
        if(local) { filter.cutoffFrequency=4200; filter.lowpassResonanceQ=1; }
        if(blocked) filter.cutoffFrequency=1100;
        source.maxDistance=3+6*effort;
        source.volume=Plugin.InhaleGain*(local?.15f+.4f*effort:.1f+.34f*effort)*(blocked?.32f:1);
        source.volume=SoundBank.Vary(source,source.volume);
        source.clip=clip;
        source.Play();
        if(kind==Breath.Exhale) source.SetScheduledEndTime(AudioSettings.dspTime+BreathSound.Expiration(effort));
        if(!local || pressure<=0 || kind==Breath.Cough || kind==Breath.Choke) return;
        var valve=SoundBank.Pick(pressure<.15f?"Valve":"Click");
        if(valve!=null) source.PlayOneShot(valve,pressure<.15f?.32f:.16f);
    }

    internal void ClearBreaths()
    {
        foreach(var source in mouths.Values) if(source!=null) Object.Destroy(source.gameObject);
        mouths.Clear();
    }

    AudioSource? tinnitus;
    AudioClip? tone;
    void Ring(PlayerControllerB? p,float level)
    {
        if(p==null || p.gameplayCamera==null || level<=0)
        {
            if(tinnitus!=null) { tinnitus.Stop(); Object.Destroy(tinnitus); tinnitus=null; }
            return;
        }
        if(tone==null) tone=SoundBank.Pick("Ring");
        if(tone==null) return;
        if(tinnitus!=null && tinnitus.gameObject!=p.gameplayCamera.gameObject)
        {
            tinnitus.Stop();
            Object.Destroy(tinnitus);
            tinnitus=null;
        }
        if(tinnitus==null)
        {
            tinnitus=p.gameplayCamera.gameObject.AddComponent<AudioSource>();
            tinnitus.spatialBlend=0; tinnitus.bypassListenerEffects=true; tinnitus.loop=true; tinnitus.volume=0;
            tinnitus.clip=tone; tinnitus.Play();
        }
        tinnitus.volume=.017f*level;
    }

    float hearingMix;
    public void Sound(PlayerControllerB? p, bool down)
    {
        var state=p==null?null:Plugin.StateFor(p);
        float hearing=state?.Hearing??0;
        var life=state?.Life;
        float distress=life?.Distress??0;
        hearing=Mathf.Max(hearing,life?.Acoustic??0);

        Ring(p,down?0:Mathf.Max(life?.Ringing??0,Mathf.Max(hearing,distress+.65f*(life?.Gasp??0)))*Plugin.RingGain);
        float recovery=Mathf.Max(Mathf.Max(distress,life?.Tension??0),hearing*.74f);
        recovery=Mathf.Max(Mathf.Max(recovery,life?.Muffling??0),life?.Acoustic??0);
        float target=Mathf.Clamp01(Mathf.Max(recovery,life?.Collapse??0))*Plugin.RingGain;
        var round=StartOfRound.Instance;
        bool orbit=round!=null && round.inShipPhase;
        bool reset=p==null || round==null || (wasDown && !down) || (orbit && !wasOrbit);
        wasDown=down;
        wasOrbit=orbit;
        if (p!=null && round!=null && !round.newGameIsLoading && !round.shipIsLeaving &&
            !Plugin.Busy(p) && IngamePlayerSettings.Instance!=null)
        {
            var settings=IngamePlayerSettings.Instance.settings;
            if (AudioListener.pause) AudioListener.pause=false;
            float volume=RecoveryRules.Volume(AudioListener.volume,settings.masterVolume,
                settings.lookSensitivity,mutedByUser);
            if (AudioListener.volume!=volume) AudioListener.volume=volume;
        }

        hearingMix=RecoveryRules.Mix(hearingMix,down?Plugin.RingGain:target,Time.deltaTime,reset);
        if(p==null) ClearPeers();
        if (p==null || round==null) { ClearFilters(); return; }
        var listener=p.activeAudioListener;
        if (listener==null || !listener.isActiveAndEnabled) listener=round.audioListener;
        if (listener==null || !listener.isActiveAndEnabled) { ClearFilters(); return; }
        if (lowPass!=null && lowPass.gameObject!=listener.gameObject) ClearFilters();
        if (hearingMix<=0) { ClearFilters(false); return; }
        if (lowPass!=null) { ApplyListener(false); return; }
        lowPass=listener.GetComponent<AudioLowPassFilter>();
        ownsLowPass=lowPass==null;
        if(ownsLowPass) lowPass=listener.gameObject.AddComponent<AudioLowPassFilter>();
        ApplyListener(true);
    }

    private void ClearFilters(bool detach=true)
    {
        if (lowPass==null) return;
        if (ownsLowPass)
        {
            lowPass.cutoffFrequency=22000;
            lowPass.enabled=false;
            // Keep a single disabled component between episodes on the same listener.
            if (!detach) return;
            Object.Destroy(lowPass);
        }
        else RestoreListener();
        lowPass=null;
        ownsLowPass=false;
    }
    public void Close()
    {

        ClearFilters();
        ClearPeers();
        ClearBreaths();
        Ring(null,0);
        tone=null;
    }

    sealed class Peer
    {
        internal Vector3 last;
        internal float next;
        internal bool left,hurt;
        internal AudioSource? suit;
        internal TraumaVoice? voice;

        internal void Detach()
        {
            if(voice!=null) { voice.Filter.Severity=0; Object.Destroy(voice); }
            voice=null;
        }
        internal void Stop()
        {
            Detach();
            if(suit!=null) Object.Destroy(suit.gameObject);
        }
    }

    readonly Dictionary<PlayerControllerB,Peer> peers=new();
    readonly List<PlayerControllerB> stale=new();
    readonly Peer ownFoot=new();
    internal void MetalFoot(PlayerControllerB player)=>Play(ownFoot,player,SuitCue.MetalStep,.55f);
    void ClearPeers()
    {
        ownFoot.Stop();
        foreach(var peer in peers.Values) peer.Stop();
        peers.Clear();
    }

    void Play(Peer peer,PlayerControllerB player,SuitCue cue,float gain)
    {
        if(Plugin.InhaleGain<=0) return;
        if(peer.suit==null)
        {
            var go=new GameObject("LT suit");
            go.transform.SetParent(player.transform,false);
            var source=peer.suit=go.AddComponent<AudioSource>();
            source.spatialBlend=1;
            source.dopplerLevel=0;
            source.rolloffMode=AudioRolloffMode.Linear;
            source.minDistance=1;
            source.maxDistance=7;
        }
        SoundBank.One(peer.suit,Acoustics.Cue(cue),gain*Plugin.InhaleGain);
    }

    internal void UpdatePeers(PlayerControllerB local,FieldSession link)
    {
        stale.Clear();
        foreach(var key in peers.Keys) stale.Add(key);
        foreach(var player in StartOfRound.Instance.allPlayerScripts)
        {
            if(player==null || player==local || !player.isPlayerControlled || player.isPlayerDead) continue;
            ulong id=player.actualClientId;
            var state=link.Read(id);
            if((state&Report.Active)==0) continue;
            stale.Remove(player);
            var at=player.transform.position;
            if(!peers.TryGetValue(player,out var peer)) peers[player]=peer=new Peer{last=at};
            // Dissonance changes mixer settings on this same stream for walkie-talkies.
            var stream=player.currentVoiceChatAudioSource;
            if(peer.voice!=null && (stream==null || peer.voice.gameObject!=stream.gameObject)) peer.Detach();
            float severity=Mathf.Max(link.Voice(id),(Plugin.StateFor(local)?.Life.Acoustic??0)*Plugin.RingGain*.64f);
            if(severity>0 && stream!=null && peer.voice==null) peer.voice=stream.gameObject.AddComponent<TraumaVoice>();
            if(peer.voice!=null) peer.voice.Filter.Severity=severity>=1?1:Plugin.VoiceFilters.Value?severity*Plugin.InhaleGain:0;

            var delta=at-peer.last;
            peer.last=at;
            delta.y=0;
            bool hurt=(state&Report.Hurting)!=0;
            bool pain=hurt && !peer.hurt;
            peer.hurt=hurt;
            if((state&Report.Down)!=0 || (at-local.transform.position).sqrMagnitude>49) continue;
            if(pain) Play(peer,player,SuitCue.Pain,.27f*Plugin.PainVolume.Value);
            if(Time.time<peer.next || Time.deltaTime<=0 || delta.sqrMagnitude>1) continue;
            float speed=delta.magnitude/Time.deltaTime;
            if(speed<.45f) continue;
            bool sprint=player.isSprinting || speed>4.8f;
            bool limp=(state&(Report.Leg|Report.LostLegs|Report.BrokenLL|Report.BrokenRL))!=0 &&
                      (state&Report.Prone)==0;
            peer.left=!peer.left;
            byte fittings=(byte)(link.Pose(id)>>56);
            if((state&(Report.LostLegs|Report.Prone))==0 && TraumaState.MetalStep(fittings,peer.left))
                Play(peer,player,SuitCue.MetalStep,.55f);
            peer.next=Time.time+(limp?(peer.left?.32f:.64f):sprint?.29f:.49f);
            Play(peer,player,SuitCue.Fabric,sprint?.32f:.18f);
            if(sprint && peer.left) Play(peer,player,SuitCue.Tank,.48f);
            if(limp) Play(peer,player,SuitCue.Limp,peer.left?.51f:.24f);
        }
        foreach(var key in stale) { peers[key].Stop(); peers.Remove(key); }
    }
}

public sealed class TraumaVoice : MonoBehaviour
{
    internal readonly VoiceFilter Filter=new();
    void OnAudioFilterRead(float[] samples,int channels)=>Filter.Process(samples,channels);
}

public sealed partial class Plugin
{
    [HarmonyLib.HarmonyPatch(typeof(IngamePlayerSettings),"ChangeMasterVolume")]
    static class VolumePatch
    {
        static void Postfix(int __0) => Effects.mutedByUser=__0==0;
    }

    [HarmonyLib.HarmonyPatch(typeof(HUDManager),"UnderwaterScreenFilters")]
    static class ListenerPatch
    {
        static void Prefix()=>Instance?.effects.RestoreListener();
        static void Postfix()=>Instance?.effects.ApplyListener(true);
    }

    internal void MetalFoot(PlayerControllerB player)=>effects.MetalFoot(player);
    partial void UpdateAcoustics(PlayerControllerB player,FieldSession link)=>effects.UpdatePeers(player,link);
}
