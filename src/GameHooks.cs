using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace LethalTrauma;

[HarmonyPatch(typeof(StartOfRound), "PassTimeToNextDay")]
internal static class NewDay
{
    private static void Postfix() => Plugin.Instance?.Body.NextDay();
}

[HarmonyPatch(typeof(PlayerControllerB),"DamagePlayerClientRpc")]
internal static class HostDamageEvent
{
    static void Postfix(PlayerControllerB __instance,int __0)
    {
        if(__0>0) Plugin.Instance?.HostDamage(__instance.actualClientId);
    }
}

[HarmonyPatch(typeof(PlayerControllerB), "DamagePlayer")]
internal static class DamageHook
{
    private static bool Prefix(PlayerControllerB __instance, out int __state)
    {
        __state = __instance.health;
        return Plugin.StateFor(__instance)?.Terminal != true;
    }

    private static void Postfix(PlayerControllerB __instance, int __state, CauseOfDeath __3, bool __5, Vector3 __6)
        => Plugin.Instance?.OnDamage(__instance, __state, __3, __5,__6);
}

[HarmonyPatch(typeof(PlayerControllerB), "FirstEmptyItemSlot")]
internal static class GrabHook
{
    private static void Postfix(PlayerControllerB __instance, GrabbableObject? __0, ref int __result)
    {
        if (__result < 0) return;
        var body = Plugin.StateFor(__instance);
        if (body == null) return;
        if (body.Immobile || body.Occupied || !body.Utility) { __result = -1; return; }
        if (__result == SlotLoss.Tool && body.SlotPenalty > 0 && body.Utility && body.Capacity > 0) return;
        if (body.SlotPenalty > 0 && body.Utility && __instance.ItemSlots != null &&
            __result >= body.Slots(__instance.ItemSlots.Length))
        {
            __result = -1;
            for (int i = 0; i < body.Slots(__instance.ItemSlots.Length); i++)
                if (__instance.ItemSlots[i] == null) { __result = i; break; }
            if (__result < 0) return;
        }
        if (!body.RestrictedHands) return;
        int occupied = 0;
        if (__instance.ItemSlots != null)
            foreach (var item in __instance.ItemSlots)
                if (item != null) occupied++;
        bool heavy = __0 != null && __0.itemProperties != null && __0.itemProperties.twoHanded;
        if (!body.CanPickUp(occupied, heavy)) __result = -1;
    }
}

[HarmonyPatch(typeof(PlayerControllerB), "Jump_performed")]
internal static class JumpHook
{
    private static bool Prefix(PlayerControllerB __instance) => !Plugin.GridOpen(__instance) && (Plugin.StateFor(__instance)?.CanJump ?? true);
}

[HarmonyPatch(typeof(PlayerControllerB), "Update")]
internal static partial class MovementHook
{
    private static void Prefix(PlayerControllerB __instance, out int __state)
    {
        var p = __instance;
        __state = 0;
        if (Plugin.StateFor(p)?.Immobile != true && !Plugin.GridOpen(p)) return;
        __state = 8 | (p.disableMoveInput ? 1 : 0) | (p.disableInteract ? 4 : 0);
        p.disableMoveInput = p.disableInteract = true;
        p.moveInputVector = default;
    }

    // Holding the sprint axis bypasses inputHoldingSprint. The game's LateUpdate
    // charges stamina from the stored sprint flag, independently of walking speed.
    private static void Postfix(PlayerControllerB __instance)
    {
        if (!__instance.isSprinting || (!Plugin.GridOpen(__instance) &&
            Plugin.StateFor(__instance)?.CanRun != false)) return;
        __instance.isSprinting = false;
        if (__instance.playerBodyAnimator != null)
            __instance.playerBodyAnimator.SetBool("Sprinting", false);
    }

    private static void Finalizer(PlayerControllerB __instance, int __state)
    {
        if (__state == 0) return;
        __instance.disableMoveInput = (__state & 1) != 0;
        __instance.disableInteract = (__state & 4) != 0;
    }

    // Scale values at the point of use. No edits to the player's base movement speed,
    // input bindings or stamina pool survive the frame. Only touch this player's controller.
    static partial void Assist(PlayerControllerB player,ref float speed);
    private static float Walk(float original, PlayerControllerB player)
    {
        var b = Plugin.StateFor(player);
        if(b==null) return original;
        float speed=original*b.Speed*(1-.32f*b.Life.HeadTilt);
        if(!b.Crawling) return speed;
        // Vanilla divides crouching speed by 1.5 after this read.
        if(b.LostLegs!=0 && !Special(player))
        {
            Step(player,b);
            speed*=b.Motor.Drive;
        }
        if(!Special(player) && !player.disableMoveInput && !b.Immobile && !Plugin.GridOpen(player)) Assist(player,ref speed);
        return speed*(player.isCrouching?1.5f:1f);
    }

    static bool Special(PlayerControllerB p)=>p.isClimbingLadder || p.inVehicleAnimation || p.inSpecialInteractAnimation;

    static void Step(PlayerControllerB p,TraumaState b)
    {
        var input=p.moveInputVector;
        bool moving=!p.disableMoveInput && !b.Immobile && !Plugin.GridOpen(p) &&
            input.x*input.x+input.y*input.y>.0001f;
        b.Motor.Step(b.State(),Time.frameCount,Time.deltaTime,moving);
    }

    private static void Balance(PlayerControllerB player)
    {
        var b=Plugin.StateFor(player);
        if(b==null || b.Immobile || Special(player)) return;
        if(b.LostLegs!=0)
        {
            Step(player,b);
            new CrawlPattern(b.State()).Steer(ref player.moveInputVector.x,ref player.moveInputVector.y,b.Motor.Drive);
            return;
        }
        if(b.Crawling || b.Occupied) return;
        MotionRules.Stagger(ref player.moveInputVector.x,ref player.moveInputVector.y,b.Life.HeadTilt);
    }

    private static float Sprint(float original, PlayerControllerB player) =>
        original > 1f && Plugin.StateFor(player)?.CanRun == false ? 1f : original;

    private static float SprintAxis(float axis,PlayerControllerB player) =>
        Plugin.StateFor(player)?.CanRun==false ? 0f : axis;

    private static bool WantsSprint(bool input, PlayerControllerB player) =>
        input && (Plugin.StateFor(player)?.CanRun ?? true);

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var walk = AccessTools.Method(typeof(MovementHook), nameof(Walk));
        var sprint = AccessTools.Method(typeof(MovementHook), nameof(Sprint));
        var wants = AccessTools.Method(typeof(MovementHook), nameof(WantsSprint));
        int sprintWindow=0;
        bool readingMove=false;
        int speedSites = 0, sprintSites = 0;
        foreach (var code in instructions)
        {
            yield return code;
            if(code.opcode==OpCodes.Ldstr && code.operand as string=="Move") readingMove=true;
            if(readingMove && code.opcode==OpCodes.Stfld && code.operand is FieldInfo move &&
               move.DeclaringType==typeof(PlayerControllerB) && move.Name=="moveInputVector")
            {
                readingMove=false;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(MovementHook),nameof(Balance)));
            }
            // v81 reads the action directly before setting its sprint flags.
            if(code.opcode==OpCodes.Ldstr && code.operand as string=="Sprint") sprintWindow=6;
            if(sprintWindow>0 && --sprintWindow>0 && code.operand is MethodInfo read &&
                read.Name=="ReadValue" && read.ReturnType==typeof(float) &&
                read.DeclaringType?.FullName=="UnityEngine.InputSystem.InputAction")
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(MovementHook),nameof(SprintAxis)));
                sprintWindow=0;
            }
            if (code.opcode != OpCodes.Ldfld || !(code.operand is FieldInfo field) ||
                field.DeclaringType != typeof(PlayerControllerB)) continue;
            MethodInfo target;
            if (field.Name == "movementSpeed" && field.FieldType == typeof(float))
            {
                target = walk;
                speedSites++;
            }
            else if (field.Name == "sprintMultiplier" && field.FieldType == typeof(float))
            {
                target = sprint;
                sprintSites++;
            }
            else if ((field.Name == "inputHoldingSprint" || field.Name == "isSprinting") &&
                     field.FieldType == typeof(bool))
                target = wants;
            else continue;
            yield return new CodeInstruction(OpCodes.Ldarg_0);
            yield return new CodeInstruction(OpCodes.Call, target);
        }
        if (speedSites == 0 || sprintSites == 0)
            throw new System.NotSupportedException("Player movement code changed. Expected movementSpeed and sprintMultiplier reads.");
    }
}

// Both horizontal and full sight tests occur in Coil-Head's AI. Only mask the
// observer who closed their eyes, and only while this particular enemy checks sight.
[HarmonyPatch(typeof(SpringManAI), "PlayerHasHorizontalLOS")]
internal static class SpringEyes
{
    private static void Postfix(PlayerControllerB __0, ref bool __result)
    {
        if (__result && Plugin.Closed(__0)) __result = false;
    }
}

[HarmonyPatch]
internal static class SpringScope
{
    [System.ThreadStatic] internal static int Depth;
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var name in new[] { "DoAIInterval", "Update", "OnCollideWithPlayer" })
        {
            var method = AccessTools.DeclaredMethod(typeof(SpringManAI), name);
            if (method != null) yield return method;
        }
    }

    private static void Prefix(out int __state) { __state = Depth; Depth++; }
    private static void Finalizer(int __state) => Depth = __state;
}

[HarmonyPatch(typeof(PlayerControllerB), "HasLineOfSightToPosition")]
internal static class SpringDirectSight
{
    private static void Postfix(PlayerControllerB __instance, ref bool __result)
    {
        if (__result && SpringScope.Depth > 0 && Plugin.Closed(__instance)) __result = false;
    }
}

[HarmonyPatch]
internal static class BlockDownInput
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var name in new[] { "PlayerLookInput", "Interact_performed", "Crouch_performed",
            "InspectItem_performed", "QEItemInteract_performed",
            "ItemSecondaryUse_performed", "ItemTertiaryUse_performed", "ScrollMouse_performed",
            "Discard_performed", "PerformEmote", "ClickHoldInteraction" })
        {
            var method = AccessTools.DeclaredMethod(typeof(PlayerControllerB), name);
            if (method != null) yield return method;
        }
    }

    private static bool Prefix(PlayerControllerB __instance, MethodBase __originalMethod)
    {
        var state = Plugin.StateFor(__instance);
        if (state == null) return true;
        string action = __originalMethod.Name;
        if (action == "PlayerLookInput")
        {
            if (state.Terminal || state.Life.Down || Plugin.GridOpen(__instance)) return false;
            Plugin.CaptureLook(__instance);
            return true;
        }
        if (state.Immobile || Plugin.GridOpen(__instance)) return false;
        if (action == "Crouch_performed" && state.Crawling) return false;
        if (action == "Interact_performed" || action == "ClickHoldInteraction")
        {
            var trigger = __instance.hoveringOverTrigger;
            if(state.Tactical && state.Carrying && trigger!=null && !state.Crawling) return true;
            if (trigger != null && trigger.isLadder && (state.Crawling || state.Occupied)) return false;
            return !state.Occupied || (trigger != null && !trigger.specialCharacterAnimation);
        }
        return !state.Occupied;
    }
}

// Reading a loaded case must not alter shared Item.weight, or write a growing
// delta into carryWeight. The shell's own vanilla weight is already included.
[HarmonyPatch]
internal static class CaseWeight
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var name in new[] { "Update", "LateUpdate", "Jump_performed", "PlayerHitGroundEffects" })
        {
            var method = AccessTools.DeclaredMethod(typeof(PlayerControllerB), name);
            if (method != null) yield return method;
        }
        yield return AccessTools.Method(typeof(HUDManager), "UpdateWeightCounter");
    }

    private static float Read(PlayerControllerB p) =>
        p.carryWeight + (Plugin.Instance?.Storage.Payload(p) ?? 0f) / 105f;

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var read = AccessTools.Method(typeof(CaseWeight), nameof(Read));
        foreach (var code in instructions)
        {
            if (code.opcode == OpCodes.Ldfld && code.operand is FieldInfo field &&
                field.DeclaringType == typeof(PlayerControllerB) && field.Name == "carryWeight" && field.FieldType == typeof(float))
            {
                code.opcode = OpCodes.Call;
                code.operand = read;
            }
            yield return code;
        }
    }
}

[HarmonyPatch(typeof(PlayerControllerB), "ActivateItem_performed")]
internal static class OpenCase
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(PlayerControllerB __instance) =>
        Plugin.Instance == null || !Plugin.Instance.TryActivate(__instance);
}

[HarmonyPatch(typeof(GrabbableObject), "UseItemOnClient")]
internal static class CaseUse
{
    // Only extend a cooldown just started by vanilla. Never delay button release,
    // modify the shared item definition or extend the timer on rejected clicks.
    private static void Postfix(GrabbableObject __instance, bool __0, bool __state)
    {
        if(!__state || !__0 || __instance.currentUseCooldown<=0 || __instance.playerHeldBy==null) return;
        var body=Plugin.StateFor(__instance.playerHeldBy);
        if(body!=null) __instance.currentUseCooldown*=body.UseTime;
    }

    [HarmonyPriority(Priority.First)]
    private static bool Prefix(GrabbableObject __instance, bool __0, out bool __state)
    {
        __state=__instance.currentUseCooldown<=0;
        var plugin = Plugin.Instance;
        if (plugin == null || !plugin.Storage.IsCase(__instance)) return true;
        if (__0 && __instance.playerHeldBy != null) plugin.TryActivate(__instance.playerHeldBy);
        return false;
    }
}

// Do this on the local input path, before the game forwards the vanilla bag action.
// Remote clients receive only the host's synchronized medical inventory.
[HarmonyPatch(typeof(GrabbableObject), "ItemInteractLeftRightOnClient")]
internal static class CollectMedical
{
    private static bool Prefix(GrabbableObject __instance, bool __0)
    {
        var plugin = Plugin.Instance;
        if (plugin == null || !(__instance is BeltBagItem bag) || plugin.Storage.Get(bag) == null)
            return true;
        if (!__0) plugin.CollectFromBag(bag);
        return false;
    }
}

[HarmonyPatch]
internal static class GuardConvertedBag
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var name in new[] { "TryCheckBagContents", "ItemActivate", "ItemInteractLeftRight" })
        {
            var method = AccessTools.DeclaredMethod(typeof(BeltBagItem), name);
            if (method != null) yield return method;
        }
    }

    private static bool Prefix(BeltBagItem __instance) =>
        Plugin.Instance?.Storage.Get(__instance) == null;
}


[HarmonyPatch(typeof(BeltBagItem), "TryAddObjectToBag")]
internal static class NoNestedCase
{
    private static bool Prefix(BeltBagItem __instance, GrabbableObject __0)
    {
        var storage = Plugin.Instance?.Storage;
        return storage == null || (!storage.IsCase(__instance) && !storage.IsCase(__0));
    }
}

[HarmonyPatch(typeof(PlayerControllerB), "ActivateItem_canceled")]
internal static class CaseRelease
{
    private static bool Prefix(PlayerControllerB __instance) =>
        Plugin.Instance == null || (!Plugin.Instance.ReleaseSupply(__instance) && !Plugin.Instance.Storage.IsCase(Cases.Held(__instance)));
}

[HarmonyPatch(typeof(PlayerControllerB), "OpenMenu_performed")]
internal static class EscapeCase
{
    private static bool Prefix(PlayerControllerB __instance) => !Plugin.GridOpen(__instance);
}

// Vanilla uses slot 50 for tools. Never shorten the networked ItemSlots array.
// An occupied disabled slot must go through the normal discard + replication path.
internal static class SlotLoss
{
    internal const int Tool = 50;
    private static readonly MethodInfo change = AccessTools.DeclaredMethod(typeof(PlayerControllerB), "SwitchToItemSlot");
    private static readonly MethodInfo sync = AccessTools.DeclaredMethod(typeof(PlayerControllerB), "SwitchToSlotServerRpc");
    private static readonly FieldInfo tossing = AccessTools.Field(typeof(PlayerControllerB), "throwingObject");
    private static bool clearing;
    internal static bool Blocked(PlayerControllerB p, int index)
    {
        var b = Plugin.StateFor(p);
        if (b == null || clearing) return false;
        if (b.Immobile || b.Occupied) return true;
        return index == Tool ? !b.Utility : b.RestrictedHands && index>=0 && p.ItemSlots!=null && !SlotHud.Visible(b,p,index);
    }

    private static void Select(PlayerControllerB p, int slot)
    {
        clearing = true;
        try
        {
            change.Invoke(p, new object?[] { slot, null });
            sync.Invoke(p, new object[] { slot });
        }
        finally { clearing = false; }
    }

    internal static void Update(PlayerControllerB p, TraumaState body)
    {
        if (body.SlotPenalty == 0 || p.ItemSlots == null || p.isGrabbingObjectAnimation) return;
        int count = body.Slots(p.ItemSlots.Length);
        if (!body.Utility)
        {
            if (p.ItemOnlySlot != null || p.isHoldingObject || System.Array.Exists(p.ItemSlots, item => item != null))
                p.DropAllHeldItemsAndSyncNonexact();
            return;
        }
        if (tossing?.GetValue(p) is true) return;
        int was = p.currentItemSlot;
        for (int i = p.ItemSlots.Length - 1; i >= count; i--)
        {
            var item = p.ItemSlots[i];
            if (item == null) continue;
            if (was != i) Select(p,i);
            if (p.currentlyHeldObjectServer == item) p.DiscardHeldObject();
            int resume = was == Tool || was < count ? was : count == 0 ? Tool : 0;
            Select(p,resume);
            return;
        }
        if (was != Tool && was >= count) Select(p, count == 0 ? Tool : 0);
    }
}

[HarmonyPatch(typeof(PlayerControllerB), "SwitchToItemSlot")]
internal static class SlotChange
{
    private static bool Prefix(PlayerControllerB __instance, int __0, GrabbableObject? __1) =>
        __1 != null || !SlotLoss.Blocked(__instance, __0);
}

[HarmonyPatch(typeof(PlayerControllerB), "NextItemSlot")]
internal static class SlotCycle
{
    private static void Postfix(PlayerControllerB __instance, bool __0, ref int __result)
    {
        var body=Plugin.StateFor(__instance);
        if(body!=null && body.RestrictedHands && __instance.ItemSlots!=null)
        {
            int length=__instance.ItemSlots.Length;
            int start=__instance.currentItemSlot;
            __result=start;
            if(start<0 || start>=length) start=__0?-1:length;
            for(int step=1;step<=length;step++)
            {
                int slot=(start+(__0?step:-step)+length)%length;
                if(SlotHud.Visible(body,__instance,slot)) { __result=slot; break; }
            }
            return;
        }
        int lost = Plugin.HandLoss(__instance);
        if (lost == 0 || __instance.ItemSlots==null) return;
        int n = lost == 2 ? 0 : System.Math.Max(0, __instance.ItemSlots.Length-2);
        int current = __instance.currentItemSlot;
        if (n == 0) __result = current;
        else if (current >= n) __result = __0 ? 0 : n - 1;
        else __result = (current + (__0 ? 1 : n-1)) % n;
    }
}

[HarmonyPatch(typeof(PlayerControllerB), "KillPlayer")]
internal static class HeadLoss
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(PlayerControllerB __instance, Vector3 __0, bool __1, CauseOfDeath __2,
        int __3, Vector3 __4, bool __5) =>
        Plugin.Instance == null || !Plugin.Instance.DelayDeath(__instance, __0, __1, __2, __3, __4, __5);
}

[HarmonyPatch(typeof(PlayerControllerB), "UseUtilitySlot_performed")]
internal static class ToolLoss
{
    private static bool Prefix(PlayerControllerB __instance) => !SlotLoss.Blocked(__instance, SlotLoss.Tool);
}
