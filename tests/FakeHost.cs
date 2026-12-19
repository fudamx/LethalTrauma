// Test fixtures only. These stand-ins are never referenced by the plugin build.
using System;
using System.Runtime.CompilerServices;
using GameNetcodeStuff;
using UnityEngine;

namespace LethalTrauma { internal static class BodyPaperdollWidget { public static void Close(){} public static void Draw(object player,TraumaState body){} } }
namespace BepInEx
{
    public sealed class BepInPlugin : Attribute { public BepInPlugin(string id, string name, string version) {} }
    public class BaseUnityPlugin
    {
        public readonly Configuration.ConfigFile Config = new();
        public bool enabled = true;
        public Log Logger = new();
        public class Log
        {
            public readonly System.Collections.Generic.List<string> entries = new();
            public void LogWarning(string text)=>Console.WriteLine(text);
            public void LogInfo(string text) { entries.Add(text); Console.WriteLine(text); }
            public void LogError(string text) => Console.Error.WriteLine(text);
        }
    }
}

namespace BepInEx.Configuration
{
    public class ConfigDescription { public ConfigDescription(string text, object constraint) {} }
    public class AcceptableValueRange<T> { public AcceptableValueRange(T from, T to) {} }
    public class ConfigEntry<T> { public T Value = default!; }
    public class ConfigFile
    {
        public ConfigEntry<T> Bind<T>(string group, string key, T value, object description) =>
            new ConfigEntry<T> { Value = value };
    }
}

namespace UnityEngine.InputSystem
{
    public class InputAction
    {
        public InputAction FindAction(string action,bool required)=>this;
        public float axis;
        public T ReadValue<T>()=>(T)(object)axis;
    }
    public enum Key { None, H, J, U, Q, V, Z, X, C, M, Escape, Y, Digit1, Digit2, Digit3, Digit4, Digit5, F3, LeftAlt, LeftArrow, RightArrow, T, R, N, Digit6, Digit7, Digit8, Digit9, Digit0, B, K }
    public class KeyState { public bool isPressed, wasPressedThisFrame, wasReleasedThisFrame; }
    public class Mouse
    {
        public class Point { public Vector2 value; public Vector2 ReadValue() => value; }
        public Point position = new();
        public KeyState leftButton = new(), rightButton = new();
        public static Mouse current = new();
    }
    public class Keyboard
    {
        public static Keyboard current = new();
        public KeyState f5Key = new(), f6Key = new(), f7Key = new(), f8Key = new(), f9Key = new();
        private KeyState[] map = System.Array.ConvertAll(new int[64], _ => new KeyState());
        public KeyState this[Key k] => map[(int)k];
    }
}

namespace UnityEngine
{
    public enum CursorLockMode { Locked, None }
    public static class Cursor { public static bool visible; public static CursorLockMode lockState; }
    public struct Vector2 { public float x, y; }
    public struct Vector3 { public float x, y, z; public static Vector3 zero => default; }
    public static class Time { public static float time, deltaTime; public static int frameCount; }
    public class Component { public GameObject gameObject=new(); }
    public class CanvasGroup:Component { public float alpha=1; public bool blocksRaycasts=true; }
    public class GameObject
    {
        public string name = "";
        public GrabbableObject? component;
        public CanvasGroup? group;
        public T AddComponent<T>() where T:CanvasGroup,new() { var c=new T(); group=c;return c; }
        public T? GetComponent<T>() where T : class => group as T ?? component as T;
    }
    public class Animator
    {
        public bool running = true;
        public void SetBool(string name, bool value) { if (name == "Sprinting") running = value; }
    }
    public class CharacterController { public Vector3 velocity; public bool isGrounded = true; }
    public class RectOffset {}
    public struct Rect { public Rect(float x, float y, float width, float height) {} }
    public enum FontStyle { Bold, Normal }
    public enum TextAnchor { MiddleCenter, MiddleLeft, MiddleRight }
    public enum EventType { Repaint }
    public class Event { public static Event current = new(); public EventType type = EventType.Repaint; }
    public class Texture2D { public static Texture2D whiteTexture = new(); }
    public class GUIStyle
    {
        public GUIStyle(GUIStyle? other) {}
        public RectOffset padding = new();
        public bool wordWrap, richText;
        public int fontSize;
        public FontStyle fontStyle;
        public TextAnchor alignment;
        public class State { public Color textColor; }
        public State normal = new();
    }
    public struct Color { public float a; public static Color white = default, black = default; }
    public struct Color32
    {
        public Color32(byte r, byte g, byte b, byte a) {}
        public static implicit operator Color(Color32 c) => default;
    }
    public static class Screen { public static int width = 1920, height = 1080; }
    public static class Mathf
    {
        public static float Ceil(float a) => MathF.Ceiling(a);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Clamp(float v, float a, float b) => Math.Clamp(v, a, b);
        public static int RoundToInt(float v) => (int)Math.Round(v);
    }
    public static class GUI
    {
        public class Skin { public GUIStyle label = new(null); }
        public static Skin skin = new();
        public static Color color;
        public static int labels, depth, boxes;
        public static void Box(Rect area,string value) => boxes++;
        public static void DrawTexture(Rect area, Texture2D tex) { boxes++; }
        public static void Label(Rect area, string value, GUIStyle style) => labels++;
    }
}

public enum CauseOfDeath
{
    Unknown, Gravity, Inertia, Kicking, Bludgeoning, Crushing, Blast, Mauling,
    Strangulation, Gunshots, Fan, Snipping, Scratching, Stabbing, Drowning
}

public class GrabbableObject
{
    public Item itemProperties = new();
    public bool IsSpawned;
    public string name = "";
    public ulong NetworkObjectId;
    public PlayerControllerB? playerHeldBy;
    public int uses;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void UseItemOnClient(bool down = true)
    {
        uses++;
        if(down && currentUseCooldown<=0) currentUseCooldown=useCooldown;
    }
    public float currentUseCooldown,useCooldown;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ItemInteractLeftRightOnClient(bool right) => uses++;
}
public class BeltBagItem : GrabbableObject
{
    public System.Collections.Generic.List<GrabbableObject> objectsInBag = new();
    public PlayerControllerB? currentPlayerChecking;
    public BeltBagItem? insideAnotherBeltBag;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void TryCheckBagContents() => uses++;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ItemInteractLeftRight(bool right) => uses++;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ItemActivate(bool used, bool down = true) => uses++;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void TryAddObjectToBag(GrabbableObject obj) => objectsInBag.Add(obj);
}
public class AllItemsList { public System.Collections.Generic.List<Item> itemsList = new(); }
public class Item { public GameObject? spawnPrefab; public bool twoHanded; public string itemName = ""; public int itemId; }
public class HUDManager
{
    public static HUDManager Instance=new();
    public Component[] itemSlotIconFrames={new(),new(),new(),new()}, itemSlotIcons={new(),new(),new(),new()};
    public Component itemOnlySlotIconFrame=new(),itemOnlySlotIcon=new(),utilitySlotKeyText=new();
    public float load;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void UpdateWeightCounter() => load = GameNetworkManager.Instance.localPlayerController!.carryWeight;
}
public class InteractTrigger { public bool isLadder, specialCharacterAnimation; }
public class QuickMenuManager { public bool isMenuOpen; }
public class GameNetworkManager
{
    public static GameNetworkManager Instance = new();
    public int gameVersionNum = 711;
    public PlayerControllerB? localPlayerController;
}
public class StartOfRound
{
    public static StartOfRound Instance = new();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void PassTimeToNextDay(int players=0) { }
    public AllItemsList allItemsList = new();
    public float drowningTimer=1;
    public bool shipHasLanded = true, newGameIsLoading, inShipPhase, shipIsLeaving;
    public int connectedPlayersAmount, events;
    public void SendChangedWeightEvent() => events++;
}

namespace GameNetcodeStuff
{
    public class PlayerControllerB
    {
        public float fallValue;
        public ulong actualClientId;
        public string playerUsername = "SomePlayer";
        public Vector2 moveInputVector;
        public bool isUnderwater, disableMoveInput, disableLookInput, disableInteract;
        public int interacts, uses;
        public float carryWeight = 1, totalWeight;
        public GrabbableObject? ItemOnlySlot;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ActivateItem_performed() => uses++;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ActivateItem_canceled() => uses++;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OpenMenu_performed() => inSpecialMenu = true;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Interact_performed() => interacts++;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public bool HasLineOfSightToPosition() => true;
        public bool isPlayerControlled = true, isPlayerDead, isInHangarShipRoom, isInsideFactory;
        public bool isHoldingObject, isGrabbingObjectAnimation, inSpecialInteractAnimation, activatingItem;
        public bool inSpecialMenu, isTypingChat, inTerminalMenu, isClimbingLadder, twoHanded, isSprinting;
        public GrabbableObject? currentlyHeldObjectServer;
        public GrabbableObject?[] ItemSlots = new GrabbableObject?[4];
        public void DamagePlayerClientRpc(int damage,int health){}
        public int health = 100, jumps, drops;
        public float movementSpeed = 5, sprintMultiplier = 2, velocity;
        public QuickMenuManager quickMenuManager = new();
        public CharacterController thisController = new();
        public Animator playerBodyAnimator = new();
        public bool inVehicleAnimation, throwingObject, isCrouching;
        public InteractTrigger? hoveringOverTrigger;
        public int looks;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void PlayerLookInput() => looks++;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Crouch_performed() => Crouch(!isCrouching);
        public void Crouch(bool value) => isCrouching=value;
        public int currentItemSlot, synced, deaths, lostItems;
        public bool AllowPlayerDeath() => true;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void KillPlayer(Vector3 force, bool spawn = true, CauseOfDeath cause = CauseOfDeath.Unknown,
            int animation = 0, Vector3 offset = default, bool drop = false)
        { deaths++; isPlayerDead = true; }
        public void DropAllHeldItemsAndSyncNonexact()
        {
            foreach (var item in ItemSlots) if (item != null) lostItems++;
            if (ItemOnlySlot != null) lostItems++;
            Array.Clear(ItemSlots,0,ItemSlots.Length);
            ItemOnlySlot = currentlyHeldObjectServer = null;
            isHoldingObject = false;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void UseUtilitySlot_performed() => SwitchToItemSlot(50);
        [MethodImpl(MethodImplOptions.NoInlining)]
        public int NextItemSlot(bool forward) => (currentItemSlot+(forward?1:3))%4;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void SwitchToItemSlot(int slot, GrabbableObject? fill=null)
        {
            currentItemSlot = slot;
            currentlyHeldObjectServer = slot==50 ? ItemOnlySlot : ItemSlots[slot];
            isHoldingObject = currentlyHeldObjectServer != null;
        }
        private void SwitchToSlotServerRpc(int slot) => synced = slot;
        public void DiscardHeldObject()
        {
            if (currentlyHeldObjectServer != null && currentItemSlot!=50 && ItemSlots[currentItemSlot]==currentlyHeldObjectServer)
            { lostItems++; ItemSlots[currentItemSlot]=null; }
            isHoldingObject = twoHanded = false;
            currentlyHeldObjectServer = null;
            drops++;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void DamagePlayer(int amount, bool sound = true, bool rpc = true, CauseOfDeath cause = CauseOfDeath.Unknown,
            int animation = 0, bool fall = false, Vector3 force = default)
        {
            health -= Math.Max(0, amount);
            if (health <= 0) KillPlayer(default,true,cause,animation);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public int FirstEmptyItemSlot(GrabbableObject? item = null) => item?.itemProperties.itemName == "Tool" && ItemOnlySlot == null ? 50 : Array.IndexOf(ItemSlots, null);
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Jump_performed() => jumps++;
        public UnityEngine.InputSystem.InputAction sprintInput=new();
        public float rawSprint;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public Vector2 ReadMove(string name)=>moveInputVector;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Update() { moveInputVector=ReadMove("Move"); rawSprint=sprintInput.FindAction("Sprint",false).ReadValue<float>(); totalWeight = carryWeight; velocity = movementSpeed * (isSprinting ? sprintMultiplier : 1f) / (isCrouching ? 1.5f : 1f); }
    }
}

public sealed class SpringManAI
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool PlayerHasHorizontalLOS(PlayerControllerB player) => true;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool DoAIInterval(PlayerControllerB player) => player.HasLineOfSightToPosition();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool Update(PlayerControllerB player) => DoAIInterval(player);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OnCollideWithPlayer() { throw new Exception("Test exception"); }
}

namespace LethalTrauma
{
    internal static class World
    {
        internal static bool blocked;
        internal static bool CanStand(PlayerControllerB player)=>!blocked;
        internal static bool aimed; internal static bool CreateDummy(PlayerControllerB p)=>true; internal static void RemoveDummy(){} internal static bool AimDummy(PlayerControllerB p)=>aimed; internal static void PoseDummy(TraumaState body){}
        public static bool near = true;
        internal static readonly System.Collections.Generic.Dictionary<ulong,PlayerControllerB> players = new();
        internal static readonly System.Collections.Generic.Dictionary<ulong,GrabbableObject> items = new();
        public static PlayerControllerB? Player(ulong id) => players.TryGetValue(id, out var p) ? p : null;
        public static GrabbableObject? ObjectById(ulong id) => items.TryGetValue(id, out var i) ? i : null;
        internal static bool Alive(ulong id) => true;
        internal static bool OnShip(ulong id) => GameNetworkManager.Instance.localPlayerController?.isInHangarShipRoom == true;
        internal static bool injectionNear=true;
        internal static bool InjectionRange(ulong a,ulong b)=>near && injectionNear;
        internal static bool WithinReach(ulong a, ulong b) => near;
        internal static bool WithinReach(ulong a, Vector3 b) => near;
        internal static PlayerControllerB? lookingAt;
        internal static Site aimedSite=Site.None;
        internal static Site Stump(PlayerControllerB p,PlayerControllerB? target,Report state)=>
            (uint)aimedSite<12 && (state&TraumaState.Flag((Limb)((int)aimedSite/3)))!=0?(Site)(3*((int)aimedSite/3)):Site.None;
        internal static Site AimSite(PlayerControllerB player,PlayerControllerB target)=>aimedSite;
        internal static PlayerControllerB? Aim(PlayerControllerB p, FieldSession link, bool rescue=false) => lookingAt;
        internal static bool Floor(PlayerControllerB p, out Vector3 v) { v = default; return true; }
        internal static bool onTarget = true;
        internal static int Nearest(PlayerControllerB p, bool aimed = false) => !aimed || onTarget ? last : 0;
        internal static int last;
        internal static void Spawn(int number, Supply kind, Vector3 at) => last = number;
        internal static void Remove(int id) { if (id == last) last = 0; }
        internal static void ClearDrops() => last = 0;
        internal static Vector2 ChatAnchor() => default;
    }

    internal sealed class SupplyImages {
        public Texture2D texture=Texture2D.whiteTexture;
        public static SupplyImages Get(Supply item)=>new();
    }
    internal static class Visor {
        public static bool MenuVisible,simulateNative;
        public static void EndMenu()=>MenuVisible=false;
        public static void Menu(TraumaState b,PlayerControllerB p,CaseMenu m,string key)=>MenuVisible=simulateNative;
        public static void Pointer(Vector2 v,ref int x,ref int y){}
        public static bool Visible=>false;
        public static void BeginFrame(){}
        public static void Hide(){}
        public static void Close(){}
        public static void HideGlass(){}
        public static void DrawGlass(PlayerControllerB p,TraumaState body){}
        public static void Glass(TraumaState body){}
        public static void Show(TraumaState b,string m,string a,string v){}
        public static bool Submerged(PlayerControllerB p)=>p.isUnderwater;
    }
    internal static class Native
    {
        public static bool Part(GrabbableObject? g)=>false;
        public static bool Matches(PlayerControllerB p,ulong id)=>AuditRules.Live(p.currentlyHeldObjectServer,id);
        public static void Consume(PlayerControllerB p,ulong id)
        {
            if(!Matches(p,id))return;
            p.currentlyHeldObjectServer!.IsSpawned=false;
            p.currentlyHeldObjectServer=null;
            p.isHoldingObject=false;
        }
        public static bool third;
        public static bool Third=>third;
        public static void Restore(){}
        public static void Toggle()=>third=!third;
        public static void Tick(PlayerControllerB? p, TraumaState b, FieldSession f){}
        public static void Clear(){}
        public static int LegacyAim(PlayerControllerB p)=>TraumaWorld.aimed;
        public static Packet PackLanding(Packet p)=>p;
        public static Packet UnpackLanding(Packet p)=>p;
        static ulong next=8000; public static ulong Create(Vector3 v){var id=next++;World.items[id]=new GrabbableObject{NetworkObjectId=id,IsSpawned=true};return id;}
        public static bool Reachable(ulong id,ulong n,Vector3 v)=>World.near;
        public static void Register(Packet p,bool b){}
        public static void Motion(Packet p){}
        public static void Remove(ulong id){}
    }
    internal sealed class Rig
    {
        public void Apply(PlayerControllerB? owner,TraumaState state,FieldSession link) {}
        public void Close() {}
        public void Restore() {}
        public void Slots(TraumaState body,PlayerControllerB p) {}
    }
    internal sealed class LiveFont
    {
        public void Close() {}
        public void Match(GUIStyle style) {}
        public static void Fit(GUIStyle style,float width,string text) {}
    }
    internal static class TraumaWorld
    {
        public static int aimed, last;
        public static ulong holder = Cases.NoId;
        public static bool together = true;
        public static void Clear() { aimed = last = 0; holder=Cases.NoId; }
        public static void Animate(PlayerControllerB? p,TraumaState body) {}
        public static int AimedPart(PlayerControllerB p) => aimed;
        public static void HideStretcher(ulong id){}
        public static bool Follow(PlayerControllerB p,ulong carrier,Rescue mode,ulong second) => together;
        public static bool CanMove(ulong id) => true;
        public static bool Together(ulong a, ulong b) => together;
        public static Vector3 Landing(ulong owner, Limb part) => default;
        public static Vector3 LastPoint(int id, Vector3 fallback) => fallback;
        public static uint Appearance(ulong id)=>0;
        public static void Spawn(int id,ulong owner,Limb part,Vector3 point,bool animate,uint suit=0) => last=id;
        public static void SetHolder(int id,ulong h,Vector3 point) => holder=h;
    }

    internal sealed class Atmosphere
    {
        public bool Diagnostic;public string Status="",Performance="";
        public void Clear(){}
        public void Update(PlayerControllerB p,TraumaState b){}
        public void After(PlayerControllerB? p,TraumaState b,FieldSession f){}
    }
    internal sealed class Effects
    {
        internal static bool echo;
        public static int whispers;
        public static void Whisper(PlayerControllerB p,int data)=>whispers++;
        public void Respire(PlayerControllerB p,int data,bool local,float pressure=-1) {}
        public void Sound(PlayerControllerB? p, bool down) => echo = down;
        public void BeforeUpdate() {}
        public void AfterAnimation(PlayerControllerB? owner, TraumaState body, FieldSession link) {}
        public void Close() => echo = false;
    }
}
