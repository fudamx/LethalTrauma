using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;

namespace LethalTrauma;

public sealed partial class Plugin
{
    bool saveChanges;
    partial void BeginLayout()
    {
        saveChanges=Config.SaveOnConfigSet;
        Config.SaveOnConfigSet=false;
        // BepInEx 5 parses all unbound settings before Awake. Remap the raw
        // values before Bind so legacy names never reach the new converters.
        var prop=typeof(ConfigFile).GetProperty("OrphanedEntries",BindingFlags.Instance|BindingFlags.NonPublic);
        if(prop?.GetValue(Config) is not IDictionary<ConfigDefinition,string> entries)
        {
            Logger.LogWarning("Cannot migrate this BepInEx version. Leaving the original file untouched.");
            saveChanges=false;
            return;
        }

        foreach(var pair in entries.ToArray())
        {
            var key=pair.Key;
            if(key.Section.Length==0 || char.IsDigit(key.Section[0])) continue;
            var target=new ConfigDefinition(Sections.Group(key.Section,key.Key),key.Key);
            if(target.Equals(key)) continue;
            if(!entries.ContainsKey(target)) entries.Add(target,pair.Value);
            entries.Remove(key);
        }
    }

    partial void FinishLayout()
    {
        Config.SaveOnConfigSet=saveChanges;
        if(saveChanges) Config.Save();
    }

    // Register the same controls LethalConfig would generate, in section order.
    // Older versions can still discover the ConfigFile through automatic scanning.
    void Start()=>RegisterMenu();
    void RegisterMenu()
    {
        try
        {
            var manager=Type.GetType("LethalConfig.LethalConfigManager, LethalConfig");
            if(manager==null) return;
            var asm=manager.Assembly;
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
            var make=asm.GetType("LethalConfig.AutoConfig.AutoConfigGenerator")?.GetMethod("GenerateConfigForEntry",flags);
            var item=asm.GetType("LethalConfig.ConfigItems.BaseConfigItem");
            if(make==null || item==null) return;
            var add=manager.GetMethod("AddConfigItem",new[]{item,typeof(Assembly)});
            if(add==null) return;
            var options=item.GetProperty("Options",flags);
            var entries=(IEnumerable<KeyValuePair<ConfigDefinition,ConfigEntryBase>>)Config;
            foreach(var pair in entries.OrderBy(p=>p.Key.Section,StringComparer.Ordinal).ThenBy(p=>Priority(p.Key.Key)))
            {
                var control=make.Invoke(null,new object[]{pair.Value});
                if(control==null) continue;
                var settings=options?.GetValue(control);
                if(pair.Key.Key is "BloodPreset" or "NativePanels" or "BloodIntensity" or "VisorCondensation" or "Eyelids" or "PeripheralVignetteIntensity" or "VoiceFilters" or "PainVolume")
                    settings?.GetType().GetProperty("RequiresRestart",flags)?.SetValue(settings,false);
                add.Invoke(null,new[]{control,typeof(Plugin).Assembly});
            }
        }
        catch(Exception ex){ Logger.LogWarning("LethalConfig fallback: "+ex.GetBaseException().Message); }
    }

    static int Priority(string key)=>key switch
    {
        "TraumaDifficulty"=>0,
        "BloodLossMultiplier"=>1,
        "SeverDamage"=>2,
        "WoundDamage"=>3,
        "LegDamage"=>4,
        "ArmDamage"=>5,
        "BlackoutSeconds"=>6,
        "SecondsPerMissingLimb"=>7,
        "BreathKey"=>8,
        "Blink"=>9,
        "Status"=>10,
        "Treat"=>11,
        "Help"=>12,
        "Carry"=>13,
        "NativePanels"=>14,
        "BloodPreset"=>15,
        "BloodIntensity"=>16,
        "PeripheralVignetteIntensity"=>17,
        "VisorCondensation"=>18,
        "Eyelids"=>19,
        "HeartbeatVolume"=>20,
        "BreathVolume"=>21,
        "RingingVolume"=>22,
        "PainVolume"=>23,
        "VoiceFilters"=>24,
        _=>100
    };
}
