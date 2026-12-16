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
    readonly Dictionary<(Breath,int),AudioClip> breaths=new();
    readonly AudioClip?[] valves=new AudioClip?[4];
    static AudioClip? impact;
    internal static void Fall(Vector3 position)
    {
        if(impact==null)
        {
            var samples=BreathSound.Fall();
            impact=AudioClip.Create("LT suit impact",samples.Length,1,BreathSound.Rate,false);
            impact.SetData(samples,0);
        }
        var go=new GameObject("LT fall");
        go.transform.position=position;
        var source=go.AddComponent<AudioSource>();
        source.clip=impact; source.spatialBlend=1; source.volume=.74f*Plugin.InhaleGain;
        source.minDistance=2; source.maxDistance=8; source.rolloffMode=AudioRolloffMode.Linear;
        source.PlayDelayed(.22f);
        Object.Destroy(go,1f);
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
        var clipKey=(kind,kind is Breath.Exhale or Breath.Pant?(data>>4)&15:0);
        if(!breaths.TryGetValue(clipKey,out var clip))
        {
            var samples=BreathSound.Airflow(kind,effort);
            clip=AudioClip.Create("LT "+kind,samples.Length,1,BreathSound.Rate,false);
            clip.SetData(samples,0);
            breaths[clipKey]=clip;
        }
        var listener=StartOfRound.Instance.audioListener;
        bool blocked=!local && listener!=null && Physics.Linecast(source.transform.position,listener.transform.position,
            StartOfRound.Instance.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore);
        var filter=source.GetComponent<AudioLowPassFilter>();
        filter.enabled=local || blocked;
        if(local) { filter.cutoffFrequency=5100; filter.lowpassResonanceQ=1.4f; }
        if(blocked) filter.cutoffFrequency=1100;
        source.maxDistance=3+6*effort;
        source.volume=Plugin.InhaleGain*(local?.15f+.4f*effort:.1f+.34f*effort)*(blocked?.32f:1);
        source.pitch=kind==Breath.Pant?1+.24f*effort:1;
        source.clip=clip;
        source.Play();
        if(!local || pressure<=0 || kind==Breath.Cough || kind==Breath.Choke) return;
        bool outward=kind==Breath.Exhale,low=pressure<.15f;
        int index=(outward?1:0)+(low?2:0);
        var valve=valves[index];
        if(valve==null)
        {
            var signal=BreathSound.Regulator(outward,low);
            valve=AudioClip.Create(low?"LT low pressure":"LT regulator",signal.Length,1,BreathSound.Rate,false);
            valve.SetData(signal,0);
            valves[index]=valve;
        }
        source.PlayOneShot(valve);
    }

    internal void ClearBreaths()
    {
        foreach(var source in mouths.Values) if(source!=null) Object.Destroy(source.gameObject);
        mouths.Clear();
        for(int i=0;i<valves.Length;i++)
        {
            if(valves[i]!=null) Object.Destroy(valves[i]);
            valves[i]=null;
        }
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
        if(tone==null)
        {
            var data=new float[BreathSound.Rate];
            for(int i=0;i<data.Length;i++) data[i]=(float)System.Math.Sin(i*(2*System.Math.PI*1450/BreathSound.Rate));
            tone=AudioClip.Create("LT ringing",data.Length,1,BreathSound.Rate,false);
            tone.SetData(data,0);
        }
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
        if(tinnitus!=null) tinnitus.pitch=1+.56f*(life?.Panic??0)-.26f*(life?.ShockFade??0);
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
        foreach(var cue in cues.Values) Object.Destroy(cue);
        cues.Clear();
        Ring(null,0);
        if(tone!=null) Object.Destroy(tone);
        tone=null;
        if(impact!=null) Object.Destroy(impact);
        impact=null;
        foreach(var clip in breaths.Values) if(clip!=null) Object.Destroy(clip);
        breaths.Clear();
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
    readonly Dictionary<SuitCue,AudioClip> cues=new();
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
        if(!cues.TryGetValue(cue,out var clip))
        {
            var samples=Acoustics.Suit(cue);
            clip=AudioClip.Create("LT "+cue,samples.Length,1,BreathSound.Rate,false);
            clip.SetData(samples,0);
            cues[cue]=clip;
        }
        peer.suit.PlayOneShot(clip,gain*Plugin.InhaleGain);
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
            if(peer.voice!=null) peer.voice.Filter.Severity=severity>=1?1:severity*Plugin.InhaleGain;

            var delta=at-peer.last;
            peer.last=at;
            delta.y=0;
            bool hurt=(state&Report.Hurting)!=0;
            bool pain=hurt && !peer.hurt;
            peer.hurt=hurt;
            if((state&Report.Down)!=0 || (at-local.transform.position).sqrMagnitude>49) continue;
            if(pain) Play(peer,player,SuitCue.Pain,.27f);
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
