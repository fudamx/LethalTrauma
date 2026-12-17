namespace LethalTrauma;

internal static class Sections
{
    internal static int Threshold(int value,float difficulty)=>value==0?0:
        System.Math.Max(1,(int)System.Math.Round(value/difficulty,System.MidpointRounding.AwayFromZero));
    internal const string Core="01. Core Gameplay & Realism", Controls="02. Controls & Keybinds",
        Hud="03. HUD & Visor Visuals", Audio="04. Audio & Immersion", Debug="05. Advanced & Debug";
    internal static string Group(string old,string key)=>key switch
    {
        "InspectMigrated025" or "HeadSeconds" or "Inhale" or "Automatic"=>Debug,
        "BreathVolume" or "HeartbeatVolume" or "RingingVolume" or "PainVolume" or "VoiceFilters"=>Audio,
        _=>old switch
        {
            "Trauma" or "Breathing" or "Medical"=>Core, "Controls"=>Controls,
            "Interface" or "Comfort"=>Hud, "Testing"=>Debug, _=>old
        }
    };
}
