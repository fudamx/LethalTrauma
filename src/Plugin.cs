using System;
using BepInEx;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LethalTrauma;

[BepInPlugin(Id, "Lethal Trauma", "0.43.1")]
public sealed partial class Plugin : BaseUnityPlugin
{
    internal const string Id = "lt.survival.lethaltrauma";
    internal static Plugin? Instance;
    internal readonly TraumaState Body = new();
    private readonly System.Random random = new();
    private readonly System.Collections.Generic.Dictionary<Key,string> labels=new();
    private string KeyLabel(Key key)
    {
        if(!labels.TryGetValue(key,out var text)) labels[key]=text=key.ToString();
        return text;
    }
    private readonly TraumaHud panel = new();
    private readonly Effects effects = new();
    internal Cases Storage { get; private set; } = new();
    private readonly CaseMenu grid = new();
    private StartOfRound? lobby;
    private ulong openWhenReady = Cases.NoId;
    private float oldMass;
    private bool inOrbit;
    private int catalogCount = -1;
    private FieldSession? field;
    internal void HostDamage(ulong actor)=>field?.DamageEvent(actor);
    partial void RestoreCargo(FieldSession session);
    partial void UpdateStains(PlayerControllerB? player,FieldSession session);
    partial void ClearStains();
    partial void StainDamage(int loss);
    partial void ReleaseStainAtlas();
    partial void SetupStains();
    partial void InstallLatePose();
    private Harmony? patches;
    private ConfigEntry<int> legDamage = null!, armDamage = null!, woundDamage = null!, airSeconds = null!;
    private ConfigEntry<bool> autoBreathing = null!;
    private ConfigEntry<Key> statusKey = null!, careKey = null!, otherKey = null!, breatheKey = null!, blinkKey = null!;
    private ConfigEntry<Key> menuKey = null!, slotKey = null!, dropKey = null!, pickupKey = null!;
    private ConfigEntry<bool> nativeHud=null!;
    private ConfigEntry<bool> testMode = null!;
    private PlayerControllerB? owner;
    private bool showPanel, showHud, releaseToContinue;
    private float nextDrop, noticeUntil, nextHint;
    private string message = "", prompt = "";
    private ulong patientId;
    private int useSlot;
    private ConfigEntry<Key> proneKey=null!;
    private ConfigEntry<Key> liftKey = null!;
    private ConfigEntry<int> lossDamage = null!;
    private readonly Atmosphere atmosphere=new();
    private ConfigEntry<float> headSeconds = null!;
    private bool finishing, forcedCrouch;
    private void Crawl(PlayerControllerB? p)
    {
        if (p != null && Body.Crawling && !Body.Carried && !Body.Terminal)
        {
            if (!p.isCrouching && !p.isClimbingLadder && !p.inSpecialInteractAnimation && !p.inVehicleAnimation)
            {
                p.Crouch(true);
                forcedCrouch = p.isCrouching;
            }
        }
        else if (forcedCrouch)
        {
            if (owner != null && !owner.isPlayerDead && owner.isCrouching) owner.Crouch(false);
            forcedCrouch = false;
        }
    }
    private Action? pendingDeath;
    private readonly Rig rig = new();
    private readonly SlotHud slotHud=new();

    internal static ConfigEntry<float> Vignette=null!, PainVolume=null!;
    internal static ConfigEntry<bool> CondensationEnabled=null!, EyelidsEnabled=null!, VoiceFilters=null!;
    ConfigEntry<float> difficulty=null!;
    int Limit(ConfigEntry<int> setting)=>Sections.Threshold(setting.Value,difficulty?.Value??1);
    internal static float GlareScale=1, InhaleGain=1, BeatGain=1, RingGain=1;
    partial void LoadAudio();
    partial void BindAudio(bool active);
    partial void ReleaseAudio();
    partial void BeginLayout();
    partial void FinishLayout();
    private void Awake()
    {
        BeginLayout();
        ConfigEntry<float> Slider(string section,string name,float value,float min,float max,string help)=>
            Config.Bind(section,name,value,new ConfigDescription(help,new AcceptableValueRange<float>(min,max)));
        difficulty=Slider(Sections.Core,"TraumaDifficulty",1,.5f,2,"Higher values lower severing, wound and fracture thresholds. Vanilla HP damage is unchanged.");
        Body.BloodLossMultiplier=Slider(Sections.Core,"BloodLossMultiplier",1,.25f,3,"Blood loss rate from wounds, internal bleeding and severed limbs. Match across the crew.").Value;
        TraumaState.ReviveSeconds=Slider(Sections.Core,"ReviveSeconds",2.5f,.5f,10,"Seconds to revive a downed teammate with Help. Match across the crew.").Value;
        Body.StretcherSpeed=Slider(Sections.Core,"StretcherSpeedMultiplier",1,.5f,1.25f,"Movement multiplier for stretcher carriers. Match across the crew.").Value;
        autoBreathing=Config.Bind(Sections.Core,"AutoBreathing",true,"Breathe automatically according to exertion and injuries. Hold the inhale key to override.");
        breatheKey = Config.Bind(Sections.Group("Controls","BreathKey"),"BreathKey", Key.Q, "Hold to inhale, keep holding at full lungs to hold breath. Release to exhale.");
        blinkKey = Config.Bind(Sections.Group("Controls","Blink"),"Blink", Key.V, "Tactical blink.");
        nativeHud=Config.Bind(Sections.Group("Interface","NativePanels"),"NativePanels",true,"Use the game HUD for inspection and the medical bag. Set false for the overlay.");
        SetupStains();
        Vignette=Slider(Sections.Hud,"PeripheralVignetteIntensity",1,0,1,"Darkening at the edges of the visor.");
        CondensationEnabled=Config.Bind(Sections.Hud,"VisorCondensation",true,"Show breath condensation on your visor.");
        EyelidsEnabled=Config.Bind(Sections.Hud,"Eyelids",true,"Show animated eyelids. Blackout darkness is preserved.");
        PainVolume=Slider(Sections.Audio,"PainVolume",1,0,1,"Pain vocalizations, relative to breathing volume.");
        VoiceFilters=Config.Bind(Sections.Audio,"VoiceFilters",true,"Apply trauma distortion to teammate voice playback including radio. Does not override muting.");
        LoadAudio();
        Body.Life.RespiratoryEvent=OnBreath;
        float LocalVolume(string name)=>Config.Bind(Sections.Group("Comfort",name),name,1f,
            new ConfigDescription("Local helmet volume. Does not change AI or teammate hearing.",new AcceptableValueRange<float>(0,1))).Value;
        InhaleGain=LocalVolume("BreathVolume");
        BeatGain=LocalVolume("HeartbeatVolume");
        RingGain=LocalVolume("RingingVolume");
        ConfigureMotion();
        GlareScale=Config.Bind(Sections.Group("Comfort","Glare"),"Glare",1f,new ConfigDescription("Light reflex, peripheral dimming and double vision.",new AcceptableValueRange<float>(0,1))).Value;
        liftKey = Config.Bind(Sections.Group("Controls","Carry"),"Carry", Key.Y, "Carry or drop a casualty or limb, drag while crouching, or join a stretcher.");
        Body.Life.BaseBlackout=Config.Bind(Sections.Group("Trauma","BlackoutSeconds"),"BlackoutSeconds",18f,new ConfigDescription("Base blackout duration.",new AcceptableValueRange<float>(1f,90f))).Value;
        Body.Life.ExtraBlackout=Config.Bind(Sections.Group("Trauma","SecondsPerMissingLimb"),"SecondsPerMissingLimb",3f,new ConfigDescription("Additional seconds per missing arm or leg.",new AcceptableValueRange<float>(0f,20f))).Value;
        lossDamage = Threshold("SeverDamage", 50, "Minimum HP lost in a heavy cutting, crushing, mauling or blast injury.");
        headSeconds = Config.Bind(Sections.Group("Trauma","HeadDelaySeconds"),"HeadDelaySeconds", 6f,
            new ConfigDescription("Time before death after head loss.", new AcceptableValueRange<float>(1f, 8f)));
        legDamage = Threshold("LegDamage", 20, "Minimum HP lost in a fall for one broken leg.");
        armDamage = Threshold("ArmDamage", 25, "Minimum HP lost to a physical hit for one broken arm.");
        woundDamage = Config.Bind(Sections.Group("Trauma","WoundDamage"),"WoundDamage", 15,
            new ConfigDescription("Minimum HP lost to an open wound. Set to 0 to disable bleeding.",
                new AcceptableValueRange<int>(0, 100)));
        airSeconds = Config.Bind(Sections.Group("Breathing","AirSeconds"),"AirSeconds", 18,
            new ConfigDescription("Seconds to empty lungs at rest, before the 8 second grace period.", new AcceptableValueRange<int>(8,90)));
        statusKey = Config.Bind(Sections.Group("Controls","Status"),"Status", Key.R, "Hold for the trauma panel.");

        proneKey=Config.Bind(Sections.Group("Controls","Prone"),"Prone",Key.N,"Toggle voluntary crawling.");
        careKey = Config.Bind(Sections.Group("Controls","Treat"),"Treat", Key.J, "Stand still and hold to treat yourself.");
        otherKey = Config.Bind(Sections.Group("Controls","Help"),"Help", Key.U, "Hold while aiming at a teammate to treat or revive them.");
        Storage = new Cases(Config.Bind(Sections.Group("Medical","AdditionalNames"),"AdditionalNames", "",
            "Additional exact display names, class names or id123 entries for a medkit, separated by semicolons. Use the same settings on the host.").Value);
        menuKey = Config.Bind(Sections.Group("Controls","OpenMedicalCase"),"OpenMedicalCase", Key.M, "Open a held medkit or convert one empty Belt Bag.");
        slotKey = Config.Bind(Sections.Group("Controls","CycleMedicalSlot"),"CycleMedicalSlot", Key.Z, "Select next medical slot.");
        dropKey = Config.Bind(Sections.Group("Controls","DropMedical"),"DropMedical", Key.X, "Place selected supply on the floor.");
        pickupKey = Config.Bind(Sections.Group("Controls","TakeMedical"),"TakeMedical", Key.C, "Pick up nearby medical supply.");
        testMode = Config.Bind(Sections.Group("Testing","SoloKeys"),"SoloKeys", false,
            "While alone, Left Alt + T toggles a training patient. Aim at it to redirect test injuries. F5 faints, F6 simulates a fall, F7 a blow, F8 a wound, F9 clears trauma. Left Alt + 1-4 remove legs then arms. Left Alt + 5 starts a fatal head injury.");
        FinishLayout();
        try
        {
            Instance = this;
            InstallLatePose();
            patches = new Harmony(Id);
            foreach(var type in typeof(Plugin).Assembly.GetTypes())
            {
                if(!type.IsDefined(typeof(HarmonyPatch),false)) continue;
                try { patches.CreateClassProcessor(type).Patch(); }
                catch(Exception error) when(AuditRules.Optional(type))
                {
                    PatchFailed(type);
                    Logger.LogWarning($"LT optional patch {type.FullName} skipped: {error}");
                }
            }
            Logger.LogInfo("Lethal Trauma 0.43.1 loaded.");
        }
        catch (Exception ex)
        {
            Instance = null;
            Logger.LogError($"Could not install Lethal Trauma. Check game version. {ex}");
            patches?.UnpatchSelf();
            enabled = false;
        }
    }

    private ConfigEntry<int> Threshold(string name, int hp, string info) =>
        Config.Bind(Sections.Group("Trauma",name),name, hp, new ConfigDescription(info, new AcceptableValueRange<int>(1, 100)));

    static partial void PatchFailed(Type type);
    private void OnDisable() { BodyPaperdollWidget.Close(); ClearMotion(); }
    private void OnDestroy()
    {
        ReleaseAudio();
        if (ReferenceEquals(Instance, this)) Instance = null;
        ReleaseStainAtlas();
        ClearRescueView();
        ClearTelemetry();
        grid.Close();
        atmosphere.Clear();
        ClearStains();
        slotHud.Clear();
        Native.Restore();
        rig.Close();
        ClearMotion();
        ClearChest();
        ClearMedicine();
        Crawl(null);
        Native.Clear();
        BodyPaperdollWidget.Close();
        Visor.Close();
        panel.Close();
        effects.Close();
        Storage.Clear();
        field?.Close();
        patches?.UnpatchSelf();
    }

    private static bool Landed()
    {
        var round = StartOfRound.Instance;
        return round != null && !round.shipIsLeaving;
    }

    private static PlayerControllerB? ActivePlayer()
    {
        var network = GameNetworkManager.Instance;
        if (network == null || StartOfRound.Instance == null || StartOfRound.Instance.shipIsLeaving ||
            (!Landed() && !StartOfRound.Instance.inShipPhase)) return null;
        var p = network.localPlayerController;
        return p != null && p.isPlayerControlled && !p.isPlayerDead && p.health > 0 ? p : null;
    }

    private void BindPlayer(PlayerControllerB? player)
    {
        if (ReferenceEquals(owner, player)) return;
        grid.Close();
        openWhenReady = Cases.NoId;
        Crawl(null);
        Training.Clear();
        owner = player;
        BindAudio(player!=null);
        pendingDeath = null;
        atmosphere.Clear();

        slotHud.Clear();
        Native.Restore();
        rig.Close();
        ClearMotion();
        ClearChest();
        ClearMedicine();
        Body.Reset();
        applying=Cases.NoId;
        measuredWith=Cases.NoId; Measurement="";
        Body.Life.Reset();
        effects.Sound(null, false);
        showPanel = showHud = releaseToContinue = false;
        nextDrop = nextHint = noticeUntil = 0;
        message = prompt = "";
    }

    internal static TraumaState? StateFor(PlayerControllerB player)
    {
        var plugin = Instance;
        return plugin != null && ReferenceEquals(plugin.owner, player) && !player.isPlayerDead
            ? plugin.Body : null;
    }

    internal static bool Closed(PlayerControllerB? p)
    {
        if (p == null || Instance == null || p.isPlayerDead) return false;
        if (ReferenceEquals(p, Instance.owner)) return Instance.Body.Life.EyesClosed || Instance.Body.Terminal;
        var report = Instance.field?.Read(p.actualClientId) ?? Report.None;
        return (report & (Report.Eyes | Report.Down | Report.Head)) != 0;
    }

    internal static int HandLoss(PlayerControllerB p)
    {
        if (StateFor(p) is TraumaState b) return b.LostArms;
        var flags = Instance?.field?.Read(p.actualClientId) ?? Report.None;
        return ((flags & Report.LostLeftArm) != 0 ? 1 : 0) + ((flags & Report.LostRightArm) != 0 ? 1 : 0);
    }

    internal bool DelayDeath(PlayerControllerB p, Vector3 velocity, bool spawn, CauseOfDeath cause,
        int animation, Vector3 offset, bool overrideDrop)
    {
        if (finishing || !ReferenceEquals(p,owner) || p.isPlayerDead) return false;
        if (Body.Terminal) return spawn && Landed();
        if(cause==CauseOfDeath.Snipping && DamageContext.Current.Source=="ClaySurgeonAI")
        {
            bool saved=false;
            Snip(p,ref saved);
            if(saved) return true;
        }
        bool spring = cause == CauseOfDeath.Strangulation && animation == 2;
        if(spawn && Landed() && p.AllowPlayerDeath() && !spring && cause!=CauseOfDeath.Snipping &&
           cause!=CauseOfDeath.Fan && field!=null && DamageContext.Current.Source!="" &&
           InjuryRules.Pick(Body,cause,DamageContext.Current,100,Limit(lossDamage),random) is Limb limb)
            RemoveLimb(limb,velocity);
        if (!spawn || !Landed() || (!spring && cause != CauseOfDeath.Snipping && cause != CauseOfDeath.Fan) ||
            !p.AllowPlayerDeath() || field == null) return false;
        p.health = Math.Max(1, p.health);
        grid.Close();
        if (Body.Carried || Body.Occupied) field.PutDown();
        Body.Spring = spring;
        Body.Sever(Limb.Head, headSeconds.Value);
        effects.Sound(p,false);
        pendingDeath = () => p.KillPlayer(velocity, spawn, cause, spring ? 2 : 0, offset, overrideDrop);
        field.Publish(Body.State(),velocity);
        showHud = showPanel = false;
        return true;
    }

    partial void Creatures(PlayerControllerB p);
    partial void Snip(PlayerControllerB p,ref bool saved);
    bool mauling=false;
    private void RemoveLimb(Limb limb,Vector3 force=default)
    {
        if (!Body.Sever(limb)) return;
        grid.Close();
        if (Body.Occupied) field?.PutDown();
        Notify("Limb lost / " + PanelLayout.Name(limb));
        if (owner != null) SlotLoss.Update(owner, Body);
        field?.Publish(Body.State(),SeverRules.Encode(force)==0?DamageContext.Current.Direction:force);
    }

    private static Impact Classify(CauseOfDeath cause, bool fall) =>
        fall || cause == CauseOfDeath.Gravity ? Impact.Fall : cause switch
        {
            CauseOfDeath.Bludgeoning or CauseOfDeath.Kicking or CauseOfDeath.Inertia => Impact.Blow,
            CauseOfDeath.Crushing or CauseOfDeath.Blast or CauseOfDeath.Mauling or
                CauseOfDeath.Gunshots or CauseOfDeath.Fan => Impact.Blow | Impact.Wound,
            CauseOfDeath.Scratching or CauseOfDeath.Snipping or CauseOfDeath.Stabbing => Impact.Wound,
            _ => Impact.None
        };

    private void PassOut(Blackout cause, int damage)
    {
        Body.Cancel();
        Body.Life.KnockOut(cause, damage, Body.Legs + Body.Arms, Body.Bleeding);
        releaseToContinue = true;
    }

    internal void OnDamage(PlayerControllerB player, int previousHp, CauseOfDeath cause, bool fall,Vector3 force=default)
    {
        if (mauling || !Landed() || previousHp <= player.health || !ReferenceEquals(ActivePlayer(), player)) return;
        BindPlayer(player);
        if (Body.Terminal) return;
        int loss = previousHp - player.health;
        var impact = Classify(cause, fall);
        var contact=DamageContext.Current;
        bool head=contact.Zone==Limb.Head || contact.Location is Site.Head or Site.Eye or Site.Ear;
        Body.Life.HeadImpact(loss,cause==CauseOfDeath.Blast,impact==Impact.Fall,
            head && cause is CauseOfDeath.Bludgeoning or CauseOfDeath.Kicking or CauseOfDeath.Inertia or CauseOfDeath.Crushing);
        var lossTarget=InjuryRules.Pick(Body,cause,contact,Body.Consecutive(contact.Source,loss,Time.time),Limit(lossDamage),random);
        if(lossTarget is Limb limb)
        {
            RemoveLimb(limb,force);
            if(cause==CauseOfDeath.Blast) Body.Localize(cause,loss,Site.None);
        }
        else
        {
            Apply(contact.Location==Site.None?impact:impact&Impact.Wound,loss);
            if((impact&Impact.Wound)!=0 && loss>=Limit(woundDamage) && Body.Bleeding>0)
                Body.Wound=contact.Location;
            Body.Localize(cause,loss,contact.Location);
            var trauma=contact.Location==Site.None?RegionalInjuries.FromDamage(cause,fall,contact.Zone,loss):
                contact.Location==Site.Chest && loss>=30?Report.Lung:0;
            Body.Injure(trauma);
            if((trauma&Report.Internal)!=0) Notify("Internal bleeding / return to ship");
            else if(trauma!=0) Notify(RegionalInjuries.Summary(trauma));
        }
        StainDamage(loss);
        if (loss >= 40 || (previousHp > 20 && player.health <= 20))
        {
            var reason = cause == CauseOfDeath.Blast ? Blackout.Blast : impact == Impact.Fall ? Blackout.Fall :
                (impact & Impact.Blow) != 0 ? Blackout.Hit : Blackout.Shock;
            PassOut(reason, loss);
        }
    }

    private void Apply(Impact impact, int loss)
    {
        var previousBleed = Body.Bleeding;
        bool left=random.Next(2)==0;
        var fracture = Body.Hit(impact, loss, left,
            Limit(legDamage), Limit(armDamage), Limit(woundDamage));
        bool leg=(impact&Impact.Fall)!=0;
        if(leg || (impact&Impact.Blow)!=0)
        {
            var limb=fracture??(Limb)((leg?0:2)+(left?0:1));
            var grade=Anatomy.Grade(loss,leg?Limit(legDamage):Limit(armDamage));
            int segment=grade==Lesion.Dislocation?0:random.Next(3);
            if(fracture.HasValue || grade<Lesion.Hairline) Body.Detail(Anatomy.Part(limb,segment),grade);
        }
        if (fracture.HasValue)
            Notify("Fracture / " + PanelLayout.Name(fracture.Value) + (Body.Bleeding > 0 ? " + bleeding" : ""));
        else if (Body.Bleeding > previousBleed)
            Notify(Body.Bleeding == 2 ? "Heavy bleeding" : "Bleeding");
    }

    private void Notify(string text, float duration = 3.2f)
    {
        message = text;
        noticeUntil = Time.time + duration;
    }

    private void Hint(string text)
    {
        if (Time.time <= nextHint || Time.time <= noticeUntil) return;
        nextHint = Time.time + 1.1f;
        Notify(text, 1f);
    }

    internal static void CaptureLook(PlayerControllerB p)
    {
        if (Busy(p) || GridOpen(p) || p.isPlayerDead || !p.isPlayerControlled ||
            p.inSpecialInteractAnimation || StartOfRound.Instance == null ||
            StartOfRound.Instance.newGameIsLoading || StartOfRound.Instance.shipIsLeaving) return;
        p.disableLookInput = false;
        if (Cursor.lockState != CursorLockMode.Locked) Cursor.lockState = CursorLockMode.Locked;
        if (Cursor.visible) Cursor.visible = false;
    }

    internal static bool Busy(PlayerControllerB p) =>
        p.isTypingChat || p.inTerminalMenu || p.inSpecialMenu ||
        (p.quickMenuManager != null && p.quickMenuManager.isMenuOpen);

    private int testArea;
    private void SoloTest(Keyboard keys)
    {
        if(keys[Key.LeftAlt].isPressed && keys[Key.F3].wasPressedThisFrame) atmosphere.Diagnostic=!atmosphere.Diagnostic;
        if (!testMode.Value || StartOfRound.Instance.connectedPlayersAmount != 0) return;
        if(keys[Key.LeftAlt].isPressed && (keys[Key.B].wasPressedThisFrame || keys[Key.K].wasPressedThisFrame))
        {
            if(keys[Key.B].wasPressedThisFrame) testArea=(testArea+1)%16;
            bool practice=owner!=null && Training.Aim(owner);
            var state=practice?Training.Patient:Body;
            var site=(Site)testArea;
            if(keys[Key.K].wasPressedThisFrame)
            {
                var next=state.Details[site]+1;
                if(testArea>=12 && next==Lesion.Dislocation) next=Lesion.Fracture;
                state.Detail(site,next>Lesion.Shattered?Lesion.Shattered:next);
            }
            string label=testArea<12?Anatomy.Label(state.Details[site]):
                state.Details[site]==0?"OK":state.Details[site]==Lesion.Bruise?"Mild":"Severe";
            Notify((practice?"Training / ":"Self / ")+site+" / "+label);
            return;
        }
        if(owner!=null && Training.Input(owner,keys,t=>Notify(t))) return;
        if(keys[Key.LeftAlt].isPressed)
        {
            if(keys.f8Key.wasPressedThisFrame) { Body.Life.SyncWater(.2f); return; }
            Report injury=keys[Key.Digit6].wasPressedThisFrame?Report.Concussion:
                keys[Key.Digit7].wasPressedThisFrame?Report.Ribs:
                keys[Key.Digit8].wasPressedThisFrame?Report.Lung:
                keys[Key.Digit9].wasPressedThisFrame?Report.Pelvis:
                keys[Key.Digit0].wasPressedThisFrame?Report.Internal:0;
            if(injury!=0)
            {
                bool practice=owner!=null && Training.Aim(owner);
                (practice?Training.Patient:Body).Injure(injury);
                Notify((practice?"Training / ":"Self / ")+(injury==Report.Internal?"Internal bleeding":RegionalInjuries.Summary(injury)));
                return;
            }
        }
        if (!keys[Key.LeftAlt].isPressed && keys[Key.F3].wasPressedThisFrame) Native.Toggle();
        if (keys[Key.LeftAlt].isPressed && keys[Key.Digit1].wasPressedThisFrame) RemoveLimb(Limb.LeftLeg);
        else if (keys[Key.LeftAlt].isPressed && keys[Key.Digit2].wasPressedThisFrame) RemoveLimb(Limb.RightLeg);
        else if (keys[Key.LeftAlt].isPressed && keys[Key.Digit3].wasPressedThisFrame) RemoveLimb(Limb.LeftArm);
        else if (keys[Key.LeftAlt].isPressed && keys[Key.Digit4].wasPressedThisFrame) RemoveLimb(Limb.RightArm);
        else if (keys[Key.LeftAlt].isPressed && keys[Key.Digit5].wasPressedThisFrame && owner != null)
            DelayDeath(owner, Vector3.zero,true,CauseOfDeath.Snipping,0,Vector3.zero,false);
        else if (keys.f5Key.wasPressedThisFrame) PassOut(Blackout.Hit, 40);
        else if (keys.f6Key.wasPressedThisFrame) Apply(Impact.Fall, Limit(legDamage));
        else if (keys.f7Key.wasPressedThisFrame) Apply(Impact.Blow, Limit(armDamage));
        else if (keys.f8Key.wasPressedThisFrame) Apply(Impact.Wound, Math.Max(1, Limit(woundDamage)));
        else if (keys.f9Key.wasPressedThisFrame)
        {
            if (Body.Occupied || Body.Carried) field?.PutDown();
            var equipped = Body.Kit;
            Body.Reset();
            Body.Equip(equipped);
            Notify("Test / injuries reset");
        }
    }

    private static bool KeyDown(Keyboard? keys, Key key, bool held = false) =>
        keys != null && key != Key.None && keys[key] != null && (held ? keys[key].isPressed : keys[key].wasPressedThisFrame);

    partial void ConfigureMotion();
    partial void RestoreMotion();
    partial void ClearMotion();

    partial void RescueInput(PlayerControllerB p, FieldSession link, bool interact, ref bool handled);
    partial void DrawRescue(FieldSession link);
    partial void ClearRescueView();
    private void Update()
    {
        Visor.BeginFrame();
        Native.Restore();
        rig.Restore();
        RestoreMotion();
        RestoreChest();

        var round = StartOfRound.Instance;
        if (round == null || !Wire.Ready || !ReferenceEquals(round,lobby) || field?.Connected == false)
        {
            BindPlayer(null);
            if(field!=null)
            {
                field.Close();
                ClearRescueView();
                ClearTelemetry();
                BodyPaperdollWidget.Close();
                Visor.Close();
                effects.Close();
                field=null;
            }
            ClearStains();
            Storage.Clear();
            lobby = round;
            catalogCount = -1;
            if (round == null || !Wire.Ready) return;
        }
        field?.AdvanceEnemies();
        if (owner != null && !owner.isPlayerDead && Body.Terminal && pendingDeath != null)
        {
            if (Landed() && !Body.Countdown(Time.deltaTime)) { field?.Publish(Body.State()); return; }
            finishing = true;
            try { pendingDeath(); }
            finally { finishing = false; pendingDeath = null; }
            BindPlayer(null);
        }
        var p = ActivePlayer();
        field?.Transition(round.shipHasLanded,round.shipIsLeaving);
        if (round.shipIsLeaving)
        {
            grid.Close();
            BindPlayer(null);
            inOrbit = false;
            return;
        }
        BindPlayer(p);
        // Late-registered items can appear after the first frame in the ship.
        if (p != null && round.allItemsList != null && round.allItemsList.itemsList != null &&
            catalogCount != round.allItemsList.itemsList.Count)
        {
            catalogCount = round.allItemsList.itemsList.Count;
            string? matches = Storage.Catalog(round);
            if (matches != null)
                Logger.LogInfo($"Medkit scan (game v{GameNetworkManager.Instance.gameVersionNum}, {catalogCount} items) — {matches}");
        }
        // A dead host still has to arbitrate first aid for the rest of the crew.
        field ??= new FieldSession(Body, new Wire(), text => Notify(text), Storage);
        RestoreCargo(field);
        field.TickGas(Time.deltaTime);
        if (p == null) { field.Publish(Report.None); return; }

        var keys = Keyboard.current;
        bool busy = Busy(p);
        if (busy || Body.Life.Down) grid.Close();
        if (!Body.Life.Down && !Body.Terminal) CaptureLook(p);
        if(Training.Active && (!testMode.Value || round.connectedPlayersAmount!=0)) Training.Clear();
        if (!busy && keys != null) SoloTest(keys);
        if (Body.Terminal) return;
        if(measuredWith!=Cases.Id(Cases.Held(p))) {measuredWith=Cases.NoId; Measurement="";}
        SlotLoss.Update(p,Body);

        if(Body.Carried || Body.Occupied || p.isClimbingLadder || p.inVehicleAnimation || p.inSpecialInteractAnimation)
            Body.Prone=false;
        else if(!busy && !grid.Open && !Body.Immobile && Body.LostLegs==0 && p.thisController!=null &&
                p.thisController.isGrounded && KeyDown(keys,proneKey.Value))
        {
            if(Body.Prone && !World.CanStand(p)) Notify("Not enough room to stand");
            else Body.Prone=!Body.Prone;
        }
        Crawl(p);
        var life = Body.Life;
        Creatures(p);
        atmosphere.Update(p,Body);
        var before = life.Cause;
        bool submerged = Visor.Submerged(p);
        if (submerged && life.Sealed) round.drowningTimer=1;
        else if (submerged)
        {
            round.drowningTimer = Math.Min(round.drowningTimer, life.Air);
            life.SyncWater(round.drowningTimer);
        }
        if(Body.UseReserve() && submerged) round.drowningTimer=life.Air;
        life.Aspiration=(Body.Regional&Report.Lung)!=0 && (Body.Bleeding>0 || (Body.Regional&Report.Internal)!=0);
        life.AutoBreathing=autoBreathing.Value && !(testMode.Value && keys!=null && keys[Key.LeftAlt].isPressed && keys.f8Key.wasPressedThisFrame);
        life.Tick(Time.deltaTime, !busy && KeyDown(keys, breatheKey.Value),
            !busy && KeyDown(keys, blinkKey.Value), p.isSprinting && Body.CanRun, submerged,
            airSeconds.Value/Body.BreathCost, Body.Legs + Body.Arms, Body.Bleeding,
            !busy && KeyDown(keys,breatheKey.Value,true));
        if (before != Blackout.None && !life.Down)
        {
            if(!Body.Carried && !Body.Crawling && !p.inVehicleAnimation && !p.isClimbingLadder && !p.inSpecialInteractAnimation && !World.CanStand(p))
            {
                Body.Prone=true;
                Crawl(p);
            }
            Notify("Recovered / " + PanelLayout.Reason(before));
        }
        int cardiacDamage=life.TakeStrain();
        if(cardiacDamage>0)
        {
            // Cardiac damage must not generate a second, external impact injury.
            bool previous=mauling;
            mauling=true;
            try { p.DamagePlayer(cardiacDamage,true,true,CauseOfDeath.Unknown); }
            finally { mauling=previous; }
        }
        if (life.Down) Body.Cancel();
        if(Body.Circulate(Time.deltaTime,p.isSprinting)) PassOut(Blackout.Bleeding,0);
        if(Body.Blood<=0 && !Body.Terminal) p.KillPlayer(Vector3.zero,true,CauseOfDeath.Unknown);
        if (p.isPlayerDead) { BindPlayer(null); field.Publish(Report.None); return; }
        effects.Sound(p, life.Down);
        UpdateAcoustics(p,field);
        UpdateResponse(p,field);
        field.Publish(Body.State(p.isInHangarShipRoom && !p.isInsideFactory),open:grid.Open && !busy);
        if(Body.Carrying && p.fallValue < -8f) field.PutDown();
        if (Body.Carried && field.Passenger(field.Id,out var carrier) && !TraumaWorld.Follow(p,carrier,field.Mode(field.Id),field.Partner(carrier)))
            field.PutDown();
        showHud = !busy && !life.Down;
        showPanel = showHud && KeyDown(keys, statusKey.Value, true);
        bool rescued=false;
        RescueInput(p,field,showHud && KeyDown(keys,liftKey.Value),ref rescued);
        if(rescued) return;
        if(Body.Web>0)
        {
            prompt="Webbed / "+(int)Math.Ceiling(Body.Web)+" s";
            Body.Cancel();
            grid.Close();
            showPanel=false;
            return;
        }
        if (Body.Carried || Body.Occupied)
        {
            grid.Close();
            Body.Cancel();
            releaseToContinue = true;
            prompt = "[" + liftKey.Value + "]  " + (Body.Carried ? "Get down" : Body.Carrying ? Body.Transport+" / Release" : "Drop item");
            if (showHud && KeyDown(keys, liftKey.Value)) field.PutDown();
            return;
        }
        if (Body.Arms > 0 && p.isHoldingObject && !Body.CanHold(p.twoHanded)
            && p.currentlyHeldObjectServer != null && !p.isGrabbingObjectAnimation
            && !p.inSpecialInteractAnimation && !p.activatingItem && Time.time >= nextDrop)
        {
            nextDrop = Time.time + .8f;
            p.DiscardHeldObject();
        }
        if (HandleBag(p, keys, field)) return;
        if (showHud && KeyDown(keys, liftKey.Value))
        {
            var patient = World.Aim(p,field,true);
            int part = Native.LegacyAim(p);
            if (p.isHoldingObject || Body.Capacity == 0) Notify("Free your hands first");
            else if (part > 0) field.Lift(Cases.NoId, part);
            else if (patient != null) field.Lift(patient.actualClientId);
            else Notify("Aim at a casualty or limb");
            Body.Cancel();
            return;
        }
        HandlesCare(p, keys, field);
    }

    internal static bool GridOpen(PlayerControllerB p) =>
        Instance != null && ReferenceEquals(Instance.owner, p) && Instance.grid.Open;

    // Intercept the normal item action before use, battery consumption or healing.
    void OnBreath(int data)
    {
        if(owner==null) return;
        effects.Respire(owner,data,true,field?.SupplyPressure(owner.actualClientId)??-1);
        field?.Breathe(data);
    }
    internal void NearbyBreath(PlayerControllerB p,int data)=>effects.Respire(p,data,false,field?.SupplyPressure(p.actualClientId)??-1);
    partial void UpdateResponse(PlayerControllerB p, FieldSession link);
    partial void UpdateAcoustics(PlayerControllerB player,FieldSession link);
    partial void RestoreChest();
    partial void ClearChest();
    internal void DeliverCase(GrabbableObject bag)=>field?.DeliverCase(bag);
    internal void Delivery(ulong id,Supply kind,Vector3 at)=>field?.Deliver(id,kind,at);
    private ulong applying=Cases.NoId;
    private Care procedure;
    private Site aimedSite;
    internal string Measurement {get;private set;}="";
    private ulong measuredWith=Cases.NoId;
    private void StartSupply(PlayerControllerB p,FieldSession link,Supply kind)
    {
        link.EquipHeld();
        if(link.Pending || Body.Treatment!=Care.None || Body.LostArms==2 || p.isGrabbingObjectAnimation) return;
        if(kind==Supply.Stretcher)
        {
            var casualty=World.Aim(p,link,true);
            if(casualty!=null) link.Lift(casualty.actualClientId);
            else link.Deploy();
            return;
        }
        var target=World.Aim(p,link);
        bool practice=Training.Aim(p);
        var id=practice?Training.Id:target==null?link.Id:target.actualClientId;
        if(!practice && (kind==Supply.Oxygen || kind==Supply.Tank))
        {
            link.Connect(id);
            return;
        }
        var state=practice?Training.Patient.State():target==null?Body.State():link.Read(id);
        if((state&Report.Head)!=0) return;
        int reading=practice?Training.Patient.Monitor:target==null?Body.Monitor:link.Reading(id);
        if(kind==Supply.Monitor || kind==Supply.Scanner)
        {
            var chart=practice?Training.Patient.Details:target==null?Body.Details:link.Details(id);
            measuredWith=Cases.Id(Cases.Held(p));
            Measurement=Medicine.Readout(kind,reading,state,chart,practice?Training.Patient.SocketStatus:target==null?Body.SocketStatus:(byte)(link.Pose(id)>>56));
            return;
        }
        aimedSite=target!=null && !practice && (kind==Supply.Bandage || kind==Supply.Pressure || kind==Supply.Splint || kind==Supply.Epinephrine)
            ?World.AimSite(p,target):Site.None;
        var c=kind switch
        {
            Supply.Prosthetic=>Care.Prosthetic, Supply.Bionic=>Care.Bionic,
            Supply.Epinephrine=>Care.Epinephrine, Supply.Pressure=>Care.Pressure, Supply.Tank=>Care.Tank, Supply.BloodBag=>Care.Transfusion,
            Supply.Bandage=>Care.Bandage, Supply.Oxygen=>Care.Oxygen, Supply.Relief=>Care.Relief,
            Supply.Splint=>Medicine.Splint(state,aimedSite),
            _=>Care.None
        };
        if(TraumaState.Attaching(c))
        {
            if(target!=null && !practice && !World.InjectionRange(link.Id,id)) {Notify("Move within 2.2 m");return;}
            aimedSite=World.Stump(p,practice?null:target,state);
            if(aimedSite==Site.None) {Notify("Aim at a missing limb");return;}
            byte status=practice?Training.Patient.SocketStatus:target==null?Body.SocketStatus:(byte)(link.Pose(id)>>56);
            if(!TraumaState.CanFit(state,status,aimedSite)){Notify("Stop stump bleeding first");return;}
        }
        var wound=practice?Training.Patient.Wound:target==null?Body.Wound:Medicine.Wound(link.Pose(id));
        if(c==Care.Epinephrine && target!=null && !practice && (!Medicine.InjectionSite(aimedSite) || !World.InjectionRange(link.Id,id)))
        { Notify("Aim at torso or arm / 2.2 m"); return; }
        if(!Medicine.Targets(c,aimedSite,wound)) {Notify("Aim at the injured area");return;}
        if(!TraumaState.Indicated(c,state,reading)){Notify("Not needed");return;}
        patientId=id;
        applying=Cases.Id(Cases.Held(p));
        procedure=c;
        Body.Advance(c,0,id!=link.Id);
        link.Aid(false,id,c,-1,aimedSite);
    }

    internal bool ReleaseSupply(PlayerControllerB p)
    {
        if(!ReferenceEquals(owner,p)) return false;
        if(applying!=Cases.NoId)
        {
            applying=Cases.NoId;
            Body.Cancel();
            field?.CancelAid();
            return true;
        }
        return field!=null && field.Held(Cases.Held(p))!=Supply.Empty;
    }

    internal bool TryActivate(PlayerControllerB p)
    {
        if (!ReferenceEquals(GameNetworkManager.Instance?.localPlayerController, p)) return false;
        if (Body.Immobile || Body.Occupied || grid.Open) return true;
        var item = Cases.Held(p);
        if(item==null && field!=null && !Busy(p) && !field.Pending && !p.isGrabbingObjectAnimation)
        {
            var teammate=World.Aim(p,field);
            var kit=Storage.Get(Cases.Held(teammate));
            if(teammate!=null && kit!=null)
            {
                int slot=field.OfferedSlot(teammate.actualClientId,kit);
                if(slot>=0 && kit[slot]!=Supply.Empty)
                {
                    field.Take(teammate.actualClientId,kit,slot);
                    return true;
                }
            }
        }
        if(Native.Part(item)) return true;
        if(field!=null && field.Held(item)!=Supply.Empty)
        {
            if(!Busy(p) && ReferenceEquals(owner,p)) StartSupply(p,field,field.Held(item));
            return true;
        }
        if (!Storage.IsCase(item)) return false;
        if (!ReferenceEquals(p, owner) || Busy(p) || p.isGrabbingObjectAnimation || field == null || field.Pending) return true;
        field.EquipHeld();
        if (!Body.Kit.Available) { openWhenReady = Cases.Id(item); return true; }
        // Preserve the Belt Bag's distinct inspect and collect actions.
        int number = item is BeltBagItem ? 0 : World.Nearest(p, true);
        if (number != 0) Stow(field, number);
        else grid.Show(Body.Kit);
        return true;
    }

    internal void CollectFromBag(BeltBagItem bag)
    {
        var p = owner;
        if (p == null || !ReferenceEquals(Cases.Held(p), bag) || !ReferenceEquals(bag.playerHeldBy, p) ||
            !ReferenceEquals(ActivePlayer(), p) || Body.Life.Down || grid.Open || Busy(p) ||
            p.isGrabbingObjectAnimation || p.inSpecialInteractAnimation || Body.Treatment != Care.None ||
            field == null || field.Pending) return;
        field.EquipHeld();
        if (Body.Kit.Available && Body.Kit.Id == Cases.Id(bag)) Stow(field, World.Nearest(p, true));
    }

    private void Stow(FieldSession link, int number)
    {
        if (!Body.Kit.Available) { Notify("Hold a medic bag"); return; }
        int slot = Body.Kit.Find(Supply.Empty);
        if (slot < 0) Notify("Medic bag full");
        else if (number == 0) Notify("No supplies nearby");
        else { Body.Kit.Select(slot); link.Pickup(number, slot); }
    }

    private void SetDown(PlayerControllerB p, FieldSession link, int slot)
    {
        if (Body.Kit[slot] == Supply.Empty) Notify("Empty slot");
        else if (World.Floor(p, out var where)) link.Drop(slot, where);
        else Notify("No room to drop item");
    }

    private bool HandleBag(PlayerControllerB p, Keyboard? keys, FieldSession link)
    {
        var previousKit=Body.Kit;
        bool inProgress=Body.Treatment!=Care.None;
        link.EquipHeld();
        if(inProgress && previousKit!=Body.Kit) releaseToContinue=true;
        float mass = Storage.Payload(p);
        if (oldMass != mass)
        {
            oldMass = mass;
            StartOfRound.Instance.SendChangedWeightEvent();
        }
        var item = Cases.Held(p);
        var kit = Body.Kit;
        if (!showHud || !grid.Same(kit)) grid.Close();
        if (!showHud || openWhenReady != Cases.Id(item)) openWhenReady = Cases.NoId;
        if (!showHud) { Body.Cancel(); releaseToContinue = true; return true; }
        if (grid.Open && (KeyDown(keys, menuKey.Value) || KeyDown(keys, Key.Escape)))
        {
            grid.Close();
            return true;
        }
        if (!grid.Open && !link.Pending && KeyDown(keys, menuKey.Value))
        {
            if (kit.Available) grid.Show(kit);
            else if (Cases.Convertible(item) && Cases.Id(item) != Cases.NoId)
            {
                openWhenReady = Cases.Id(item);
                link.Convert(openWhenReady);
            }
            else if (Storage.Native(item)) openWhenReady = Cases.Id(item);
            else if (item is BeltBagItem) Notify("Empty belt bag required");
            else if (item != null && item.itemProperties != null)
                Notify("Not a medic bag / " + item.itemProperties.itemName + "  id" + item.itemProperties.itemId);
            else Notify("Hold a medic bag or empty belt bag");
        }
        if (openWhenReady != Cases.NoId && Body.Kit.Id == openWhenReady)
        {
            grid.Show(Body.Kit);
            openWhenReady = Cases.NoId;
        }
        if (grid.Open)
        {
            Body.Cancel();
            releaseToContinue = true;
            prompt = "";
            if (link.Pending) return true;
            var click = grid.Poll(Body.Kit, out int from, out int to);
            if (click == ClickKind.Move)
            {
                Body.Kit.Select(to);
                link.Move(from, to);
                return true;
            }
            if (click == ClickKind.Drop) { SetDown(p, link, from); return true; }
        }
        if (Body.Kit.Available && !link.Pending && grid.Drag < 0 && Body.Treatment == Care.None)
        {
            if (KeyDown(keys, slotKey.Value))
            {
                Body.Kit.Cycle();
                if (!grid.Open)
                {
                    var itemName=MedicalKit.Name(Body.Kit[Body.Kit.Selected]);
                    Notify($"Slot {Body.Kit.Selected + 1} / {itemName}", 1.4f);
                }
            }
            if (KeyDown(keys, dropKey.Value)) SetDown(p, link, Body.Kit.Selected);

        }
        return grid.Open;
    }

    private void HandlesCare(PlayerControllerB p, Keyboard? keys, FieldSession link)
    {
        bool help = KeyDown(keys, otherKey.Value, true);
        bool self = KeyDown(keys, careKey.Value, true);
        bool hold = help || self;
        if (!hold) releaseToContinue = false;
        if (!showHud && hold) releaseToContinue = true;
        prompt = "";
        if (!showHud || link.Pending) { ReleaseSupply(p); Body.Cancel(); return; }
        var kit = Body.Kit;
        var target = World.Aim(p, link);
        bool practice=Training.Aim(p);
        var report = practice?Training.Patient.State():target == null ? Report.None : link.Read(target.actualClientId);
        bool remote=showPanel && (practice || target!=null) && (!self || help);
        Body.Subject=remote?practice?"Training":target!.playerUsername:"";
        Body.Exam=remote?report:Body.State();
        Body.ExamSockets=remote?practice?Training.Patient.SocketStatus:(byte)(link.Pose(target!.actualClientId)>>56):Body.SocketStatus;
        Body.ExamDetails=remote?practice?Training.Patient.Details:link.Details(target!.actualClientId):Body.Details;
        Body.ExamHealth=remote?practice?Training.Health:target!.health:p.health;
        Body.Reading=remote?practice?Training.Patient.Monitor:link.Reading(target!.actualClientId):Body.Monitor;
        Body.ExamKey=KeyLabel(remote?otherKey.Value:careKey.Value);
        var offer = (report&Report.Down)!=0?Care.Wake:Care.None;
        if(applying!=Cases.NoId)
        {
            bool other=patientId!=link.Id;
            var velocity=p.thisController?.velocity??Vector3.zero;
            if(TraumaState.Attaching(procedure) &&
                (World.Stump(p,other && !practice?target:null,other?report:Body.State())!=aimedSite ||
                !TraumaState.CanFit(other?report:Body.State(),!other?Body.SocketStatus:practice?Training.Patient.SocketStatus:(byte)(link.Pose(patientId)>>56),aimedSite)) ||
                (procedure==Care.Epinephrine || TraumaState.Attaching(procedure)) && other && !practice && !World.InjectionRange(link.Id,patientId) ||
                Body.Treatment!=procedure || applying!=Cases.Id(Cases.Held(p)) ||
                other && (practice?patientId!=Training.Id:target==null || patientId!=target.actualClientId) ||
                !TraumaState.Indicated(procedure,other?report:Body.State(),
                    !other?Body.Monitor:practice?Training.Patient.Monitor:link.Reading(patientId)) ||
                velocity.x*velocity.x+velocity.z*velocity.z>=.09f || p.isClimbingLadder ||
                p.inSpecialInteractAnimation || p.thisController==null || !p.thisController.isGrounded)
            {
                ReleaseSupply(p);
                return;
            }
            if(Body.Advance(procedure,Time.deltaTime,other))
            {
                applying=Cases.NoId;
                link.Aid(true,patientId,procedure,-1,aimedSite);
            }
            return;
        }
        var heldKind=link.Held(Cases.Held(p));
        if(heldKind!=Supply.Empty)
        {
            if(heldKind==Supply.Prosthetic || heldKind==Supply.Bionic)
            {
                var socket=World.Stump(p,practice?null:target,practice||target!=null?report:Body.State());
                var status=practice?Training.Patient.SocketStatus:target==null?Body.SocketStatus:(byte)(link.Pose(target.actualClientId)>>56);
                prompt=socket==Site.None?"Aim at a missing limb":
                    (TraumaState.Socket(status,(int)socket/3)==3?"Stop bleeding / ":"[Hold LMB] Fit / ")+
                    (target==null?"Self":target.playerUsername)+" / "+(Limb)((int)socket/3);
                return;
            }
            prompt=(!practice && (heldKind==Supply.Tank || heldKind==Supply.Oxygen)?"[LMB] Connect / disconnect ":
                MedicalKit.Instant(heldKind)?"[LMB] ":"[Hold LMB] ")+MedicalKit.Name(heldKind)+" / "+(practice?"Training":target==null?"Self":target.playerUsername);
            return;
        }
        if(practice) prompt=offer==Care.Wake?"["+otherKey.Value+"] Wake / Training":"["+statusKey.Value+"] Inspect / Training";
        else if (target != null && offer != Care.None)
            prompt = "[" + otherKey.Value + "]  " + PanelLayout.ActionName(offer) + " • " + target.playerUsername;
        else if (kit.Available && World.Nearest(p) != 0) prompt = "[E] Grab   [LMB] Pack";
        else if (kit.Available) prompt = "[LMB] Medic bag   " + (4-kit.Count(Supply.Empty)) + " / 4";
        else if (Cases.Convertible(Cases.Held(p))) prompt = "["+ menuKey.Value +"] Convert to medic bag";
        if (!p.isHoldingObject && Body.Capacity > 0)
        {
            var offered=Storage.Get(Cases.Held(target));
            int slot=target==null?-1:link.OfferedSlot(target.actualClientId,offered);
            if(slot>=0 && offered!=null && offered[slot]!=Supply.Empty)
                prompt="[LMB] Take "+MedicalKit.Name(offered[slot])+" / "+target!.playerUsername;
            else if (TraumaWorld.AimedPart(p) > 0) prompt = "[E] Grab limb";
            else if (target != null && (report & (Report.Loss | Report.Down | Report.Leg | Report.Pelvis)) != 0 && (report & Report.Head) == 0)
                prompt = "["+liftKey.Value+"] "+(link.Passenger(target.actualClientId,out _)?"Join stretcher":FieldSession.Select(report,p.isCrouching).ToString())+" / " + target.playerUsername + (offer != Care.None ? "   ["+otherKey.Value+"] Treat" : "");
        }
        if (!hold || releaseToContinue) { Body.Cancel(); return; }
        var motion = p.thisController != null ? p.thisController.velocity : Vector3.zero;
        bool still = !p.inSpecialInteractAnimation && !p.isClimbingLadder && !p.isGrabbingObjectAnimation
            && !p.activatingItem && p.thisController != null && p.thisController.isGrounded
            && motion.x*motion.x + motion.z*motion.z < .09f;
        bool ship = p.isInHangarShipRoom && !p.isInsideFactory;
        var action = help ? offer : ship && (Body.State()&Report.Injured)!=0?Care.Ship:Care.None;
        if(!TraumaState.Hands(Body.State(),action))
        {
            Body.Cancel();
            Hint("Ask a teammate for help");
            return;
        }
        if(Body.Focus!=Care.None && action==Care.None)
        {
            if(Body.Treatment!=Care.None) releaseToContinue=true;
            Body.Cancel();
            Hint("Check selected injury and supplies");
            return;
        }
        action=TraumaState.Exact(action,help?report:Body.State());
        if (!still || action == Care.None)
        {
            if(Body.Treatment!=Care.None) releaseToContinue=true;
            Body.Cancel();
            Hint(!still ? "Stand still to treat" : help ? "Move closer and check supplies" :
                (Body.State() & Report.Injured) != 0 ? ("Equip a supply and click LMB") : Body.Injured ? "Limbs restored in orbit" : "No injuries");
            return;
        }
        ulong id = help ? practice?Training.Id:target!.actualClientId : link.Id;
        if(Body.Treatment!=Care.None && (patientId!=id || Body.Treatment!=action))
        {
            Body.Cancel();
            releaseToContinue=true;
            return;
        }
        if (Body.Treatment != action || patientId != id)
        {
            Body.Cancel();
            patientId = id;
            Supply required = MedicalKit.Required(action);
            useSlot = required == Supply.Empty ? -1 : kit.Find(required);
            link.Aid(false, id, action, useSlot);
        }
        if (!Body.Advance(action, Time.deltaTime,help)) return;
        releaseToContinue = true;
        link.Aid(true, patientId, action, useSlot);
    }

    partial void DrawMedicine(FieldSession session);
    partial void ClearMedicine();

    partial void DrawTelemetry();
    partial void ClearTelemetry();
    partial void BeginView();
    partial void EndView();
    partial void CheckRest(ref bool idle);
    internal void RenderFrame()
    {
        DrawTelemetry();
        if(nativeHud.Value && field!=null && owner!=null && showHud && !Body.Terminal && !Body.Life.Down && (grid.Open || showPanel))
            Visor.Menu(Body,owner,grid,KeyLabel(careKey.Value));
        else Visor.EndMenu();
        slotHud.Refresh(Body,owner);
        grid.FreeCursor();
        if (field != null)
        {

            BeginView();
            bool idle=false;
            CheckRest(ref idle);
            if(!idle)
            {
                TraumaWorld.Animate(owner, Body);
                rig.Apply(owner, Body, field);
            }
            Native.Tick(owner, Body, field);
            DrawMedicine(field);
            atmosphere.After(owner,Body,field);
            DrawRescue(field);
            if(!idle) UpdateStains(owner,field);
            EndView();
            if(owner!=null && !Body.Terminal && (Body.Life.Down || showHud && !showPanel && !grid.Open))
                Visor.DrawGlass(owner,Body);
            else Visor.HideGlass();
        }
        else Visor.HideGlass();
        if(field!=null && owner!=null && !owner.isPlayerDead && showHud && !Body.Terminal && !Body.Life.Down)
        {
            BodyPaperdollWidget.Draw(owner,Body);
            Visor.Show(Body,Time.time<noticeUntil ? message : prompt,"","");
        }
        else { BodyPaperdollWidget.Close(); Visor.Hide(); }
    }

    private void OnGUI()
    {
        if (owner == null || owner.isPlayerDead || Event.current.type != EventType.Repaint) return;
        if (Body.Terminal) { panel.FinalSeconds(Body.HeadTime); return; }
        if (Body.Life.Darkness>0 && !Busy(owner)) panel.Blackout(Body.Life.Darkness);
        if (Body.Life.Down) { panel.Unconscious(Body.Life); return; }
        if(Body.Sight>0) panel.Impaired(Body.Sight,Body.Blur>0);
        if(atmosphere.Diagnostic)
        {
            GUI.Box(new Rect(8,50,Math.Min(620,Screen.width-16),32),atmosphere.Status);
            GUI.Box(new Rect(8,82,Math.Min(620,Screen.width-16),28),atmosphere.Performance);
        }
        if (!Visor.MenuVisible && showHud && (!inOrbit || !Visor.Visible || showPanel || grid.Open || Time.time < noticeUntil))
        {
            panel.Draw(Body, owner.health, owner.isInHangarShipRoom && !owner.isInsideFactory,
                showPanel, Time.time < noticeUntil ? message : prompt, KeyLabel(statusKey.Value),
                KeyLabel(careKey.Value), KeyLabel(breatheKey.Value), KeyLabel(blinkKey.Value), KeyLabel(slotKey.Value),
                grid, KeyLabel(pickupKey.Value), KeyLabel(dropKey.Value), KeyLabel(menuKey.Value), inOrbit);
        }

        if(showHud && !grid.Open && !showPanel && Body.Treatment!=Care.None)
            panel.Procedure(Body,patientId==Training.Id?"Training":patientId==field?.Id?"Self":
                World.Player(patientId)?.playerUsername??"Teammate");

    }
}
