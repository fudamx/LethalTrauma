// Offline metadata checks. Neither the game nor Unity is loaded into the process.
using Mono.Cecil;
using Mono.Cecil.Cil;

bool metadataOnly = args.LastOrDefault() == "--metadata-only";
var paths = metadataOnly ? args[..^1] : args;
string pluginPath = paths.Length == 2 ? paths[1] : "src/bin/Release/netstandard2.1/LethalTrauma.dll";
if (paths.Length is < 1 or > 2 || !File.Exists(pluginPath) ||
    !File.Exists(Path.Combine(paths[0], "Assembly-CSharp.dll")))
{
    Console.Error.WriteLine("Build src -c Release first. Usage: dotnet run --project compat -- <Managed> [LethalTrauma.dll] [--metadata-only]");
    return 2;
}

using var game = ModuleDefinition.ReadModule(Path.Combine(paths[0], "Assembly-CSharp.dll"));
using var plugin = ModuleDefinition.ReadModule(pluginPath);
Console.WriteLine($"Checking {plugin.Assembly.Name} against {game.FileName}");
int errors = 0;
void Check(bool valid, string description)
{
    Console.WriteLine((valid ? "OK  " : "FAIL  ") + description);
    if (!valid) errors++;
}

const string player = "PlayerControllerB", coil = "SpringManAI", bag = "BeltBagItem", grab = "GrabbableObject";
PatchTarget[] bindings;
try { bindings = PatchTarget.Discover(plugin).ToArray(); }
catch (InvalidDataException e)
{
    Console.Error.WriteLine("FAIL  " + e.Message);
    return 1;
}
var methods = new Dictionary<(string type, string name), MethodDefinition>();
Check(bindings.Length > 0, "registered Harmony patches found");
foreach (var group in bindings.GroupBy(h => (h.Type, h.Name)).OrderBy(g => g.Key))
{
    var (type, name) = group.Key;
    var hits = game.GetType(type)?.Methods.Where(m => m.Name == name).ToArray() ?? [];
    if (hits.Length != 1 || !hits[0].HasBody)
    {
        Check(false, $"{type}.{name}: expected one method with IL, found {hits.Length} candidates");
        continue;
    }
    var original = hits[0];
    methods.Add((original.DeclaringType.Name, name), original);
    foreach (var patch in group)
    {
        var issues = patch.Issues(original).ToArray();
        Check(issues.Length == 0, $"{original.FullName} ← {patch.Handler.DeclaringType.Name}.{patch.Handler.Name} " +
            string.Join(", ", issues));
    }
}
Console.WriteLine($"{bindings.Select(b => b.Handler).Distinct().Count()} handlers, {bindings.Length} bindings, {methods.Count} unique Harmony targets.");
if (errors != 0) return 1;

// SlotLoss calls this private RPC through reflection. It is not a Harmony target.
var sync = game.GetType("GameNetcodeStuff.PlayerControllerB").Methods
    .Where(m => m.Name == "SwitchToSlotServerRpc").ToArray();
Check(sync is [{ IsStatic: false, HasBody: true }], "slot sync RPC");
if (errors != 0) return 1;
methods.Add((player, "SwitchToSlotServerRpc"), sync[0]);
// __args indexing and reflection cannot be inferred from named Harmony parameters.
Argument(player,"DamagePlayerFromOtherClientClientRpc",1,"Vector3");
Argument(player,"DamagePlayerFromOtherClientClientRpc",2,"Int32");
Argument("ShotgunItem","ShootGun",0,"Vector3");
Argument("ShotgunItem","ShootGun",1,"Vector3");
void Argument(string type, string name, int slot, string expected)
{
    var parameters = methods[(type, name)].Parameters;
    Check(parameters.Count > slot && parameters[slot].ParameterType.Name == expected,
        $"{type}.{name} __{slot} = {expected}");
}
Argument(player,"SwitchToSlotServerRpc",0,"Int32");

if (metadataOnly)
{
    Console.WriteLine($"Metadata only. No IL insertion checks. {errors} errors.");
    return errors == 0 ? 0 : 1;
}

// Validate the IL consumed by every transpiler. A newly registered transpiler must
// have an explicit check rather than silently relying on the generic type checks.
var selectors = bindings.Where(p => p.Stage == "Transpiler").ToHashSet();
IList<Instruction> Site(string owner, string type, string method)
{
    var definition = methods[(type, method)];
    bool registered = selectors.RemoveWhere(p => p.Handler.DeclaringType.Name == owner &&
        p.Type == definition.DeclaringType.FullName && p.Name == method) == 1;
    Check(registered, $"{owner} targets {type}.{method}");
    return definition.Body.Instructions;
}
bool InputRead(Instruction i, string result) => i.Operand is GenericInstanceMethod
    { Name: "ReadValue", DeclaringType.FullName: "UnityEngine.InputSystem.InputAction" } read &&
    read.GenericArguments.Count == 1 && read.GenericArguments[0].FullName == result;

var movement = Site("MovementHook",player,"Update");
Check(movement.Select((op,i) => (op,i)).Any(x => x.op.Operand is "Move" &&
    movement.Skip(x.i + 1).Any(i => i.OpCode == OpCodes.Stfld && i.Operand is FieldReference
        { Name: "moveInputVector", DeclaringType.Name: player, FieldType.FullName: "UnityEngine.Vector2" })),
    "Move action stores a Vector2 on the player");
Check(movement.Select((op,i) => (op,i)).Any(x => x.op.Operand is "Sprint" &&
    movement.Skip(x.i + 1).Take(4).Any(i => InputRead(i, "System.Single"))),
    "Sprint action has ReadValue<float> inside MovementHook's window");

var look = Site("WeightedLook",player,"PlayerLookInput");
Check(look.Any(i => i.OpCode == OpCodes.Ldfld && i.Operand is FieldReference
    { Name: "lookSensitivity", FieldType.FullName: "System.Int32" }), "look sensitivity read");
Check(look.Any(i => InputRead(i, "UnityEngine.Vector2")), "mouse delta ReadValue<Vector2>");
foreach (string name in new[] { "PlayFootstepSound", "PlayFootstepServer", "PlayFootstepLocal" })
{
    var steps = Site("QuietSteps",player,name);
    foreach (float k in name == "PlayFootstepSound" ? new[] { .9f,.6f } : new[] { 17f,22f })
        Check(steps.Any(i => i.OpCode == OpCodes.Ldc_R4 && i.Operand is float n && n == k), $"{name} loads {k}");
}
foreach (string name in new[] { "Update", "LateUpdate", "Jump_performed", "PlayerHitGroundEffects", "UpdateWeightCounter" })
{
    var weight = Site("CaseWeight",name == "UpdateWeightCounter" ? "HUDManager" : player,name);
    var fields = weight.Where(i => i.OpCode == OpCodes.Ldfld && i.Operand is FieldReference
        { Name: "carryWeight", DeclaringType.Name: player }).ToArray();
    // In v81 jump and landing do not read carryWeight. CaseWeight is a no-op on these two.
    bool optional = name is "Jump_performed" or "PlayerHitGroundEffects";
    Check((optional || fields.Length > 0) && fields.All(i => i.Operand is FieldReference
        { FieldType.FullName: "System.Single" }), $"{name}: carryWeight reads = {fields.Length}");
}

var saving = Site("Save","GameNetworkManager","SaveItemsInShip");
Check(saving.Any(i => i.OpCode == OpCodes.Ldfld && i.Operand is FieldReference
    { Name: "itemProperties", DeclaringType.Name: grab, FieldType.Name: "Item" }), "cargo template substitution");
Check(saving.Count(i=>i.Operand is MethodReference m && m.Name=="get_transform" &&
    i.Previous.OpCode==OpCodes.Ldelem_Ref && i.Next.Operand is MethodReference pos && pos.Name=="get_position")==1,
    "one cargo capture per stored position");
var loading = Site("Load","StartOfRound","LoadShipGrabbableItems");
Check(loading.Select((op,i)=>(op,i)).Count(x=>x.i>=6 && x.op.Operand is GenericInstanceMethod m &&
    m.Name=="GetComponent" && m.GenericArguments[0].Name=="GrabbableObject" &&
    loading[x.i-5].OpCode==OpCodes.Ldelem_Any && loading[x.i-6].OpCode==OpCodes.Ldloc_S)==1,
    "restored grabbable uses the saved position index");
var delivery = Site("Delivery","ItemDropship","OpenShipDoorsOnServer");
var prefab=delivery.FirstOrDefault(x=>x.Operand is FieldReference f && f.Name=="spawnPrefab");
var spawn=delivery.FirstOrDefault(x=>x.Operand is MethodReference m && m.Name=="Spawn" && m.DeclaringType.Name=="NetworkObject");
Check(prefab!=null && spawn!=null && prefab.Offset<spawn.Offset && spawn.Next.OpCode==OpCodes.Ldloc_2,
    "dropship loads ordered prefab then spawned object");
Check(methods[(player,"FirstEmptyItemSlot")].Body.Instructions.Any(i => i.Operand is sbyte v && v == 50), "utility slot 50");
void Reads(string type, string name, string field, string dataType = "Single")
{
    int count = methods[(type,name)].Body.Instructions.Count(i => i.OpCode.Code == Code.Ldfld &&
        i.Operand is FieldReference f && f.DeclaringType.Name == player && f.Name == field && f.FieldType.Name == dataType);
    Check(count > 0, $"{type}.{name} reads {field} ({count})");
}
Reads(player,"Update","movementSpeed");
Reads(player,"Update","sprintMultiplier");
Reads(player,"Update","inputHoldingSprint","Boolean");
Reads(player,"LateUpdate","isSprinting","Boolean");
foreach (var missing in selectors) Check(false, $"Missing IL checks for {missing}");
Check(methods[("HUDManager","UpdateWeightCounter")].Body.Instructions.Any(i => i.Operand is float k && k == 105f),
    "HUD has expected pound conversion factor");
void Calls(string type, string name, string other, string action)
{
    bool found = methods[(type,name)].Body.Instructions.Any(i => i.Operand is MethodReference m &&
        m.DeclaringType.Name == other && m.Name == action);
    Check(found, $"{type}.{name} calls {other}.{action}");
}
foreach (string tick in new[] { "DoAIInterval", "Update" })
{
    Calls(coil,tick,player,"HasLineOfSightToPosition");
    Calls(coil,tick,coil,"PlayerHasHorizontalLOS");
}
Calls(player,"ActivateItem_performed",grab,"UseItemOnClient");
Calls(player,"ItemSecondaryUse_performed",grab,"ItemInteractLeftRightOnClient");
Calls(bag,"ItemActivate",bag,"TryCheckBagContents");
Calls(bag,"ItemInteractLeftRight",bag,"TryAddObjectToBag");
Console.WriteLine($"{methods.Count} game methods inspected, {errors} errors.");
return errors == 0 ? 0 : 1;
