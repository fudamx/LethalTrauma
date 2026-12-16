using System;
namespace LethalTrauma;

internal static class BreathSound
{
    internal static float BeatVolume(float pulse,float gain)=>
        .24f*Math.Clamp((pulse-105)/70,0,1)*Math.Clamp(gain,0,1);
    internal const int Rate=24000;
    internal static float Expiration(float effort)=>.25f+1.2f*Math.Clamp(effort,0,1);
    internal static string Cue(Breath kind)=>kind switch
    {
        Breath.Inhale or Breath.Deep=>"Inhale", Breath.Exhale=>"Exhale",
        Breath.Pant or Breath.Panic=>"Pant", Breath.Gasp=>"Gasp",
        Breath.Cough=>"Cough", Breath.Choke=>"Choke", _=>""
    };

    // Bundled clips are canonical PCM16, mono, 24 kHz with no extra chunks.
    internal static float[]? Read(System.IO.Stream? stream)
    {
        if(stream==null || stream.Length<46 || stream.Length>Rate*10+44) return null;
        using var r=new System.IO.BinaryReader(stream);
        if(r.ReadUInt32()!=0x46464952 || r.ReadUInt32()!=stream.Length-8 ||
           r.ReadUInt32()!=0x45564157 || r.ReadUInt32()!=0x20746d66 || r.ReadUInt32()!=16 ||
           r.ReadInt16()!=1 || r.ReadInt16()!=1 || r.ReadInt32()!=Rate || r.ReadInt32()!=Rate*2 ||
           r.ReadInt16()!=2 || r.ReadInt16()!=16 || r.ReadUInt32()!=0x61746164) return null;
        int bytes=r.ReadInt32();
        if(bytes!=stream.Length-44 || bytes%2!=0) return null;
        var samples=new float[bytes/2];
        for(int i=0;i<samples.Length;i++) samples[i]=r.ReadInt16()/32768f;
        return samples;
    }
}
