// Offline metadata checks. Neither the game nor Unity is loaded into the process.
using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Text.RegularExpressions;

if (args.Length != 1 || !File.Exists("src/GameHooks.cs"))
{
    Console.Error.WriteLine("Run from the project root: dotnet run --project compat -- <path-to-Managed>");
    return 2;
}

using var game = ModuleDefinition.ReadModule(Path.Combine(args[0], "Assembly-CSharp.dll"));
var source = File.ReadAllText("src/GameHooks.cs");
var hooks = new HashSet<(string type, string name)>();
// Cover attribute patches, AccessTools.Method and the four declared-method loops.
foreach (Match m in Regex.Matches(source, """(?:HarmonyPatch|AccessTools\.(?:Declared)?Method)\(typeof\((\w+)\), "(\w+)"\)"""))
    hooks.Add((m.Groups[1].Value, m.Groups[2].Value));
foreach (Match loop in Regex.Matches(source, @"foreach \(var name in new\[\] \{([^}]+)\}.*?DeclaredMethod\(typeof\((\w+)\)", RegexOptions.Singleline))
    foreach (Match m in Regex.Matches(loop.Groups[1].Value, @"(?<="")\w+(?="")"))
        hooks.Add((loop.Groups[2].Value, m.Value));

hooks.Add(("Terminal","Start"));
hooks.Add(("Terminal","SetItemSales"));
hooks.Add(("MaskedPlayerEnemy","HitEnemy"));
hooks.Add(("ItemDropship","OpenShipDoorsOnServer"));
hooks.Add(("GameNetworkManager","SaveItemsInShip"));
hooks.Add(("StartOfRound","LoadShipGrabbableItems"));
int errors = 0;
void Check(bool valid, string description)
{
    Console.WriteLine((valid ? "OK  " : "FAIL  ") + description);
    if (!valid) errors++;
}

const string player = "PlayerControllerB", coil = "SpringManAI", bag = "BeltBagItem", grab = "GrabbableObject";
var methods = new Dictionary<(string type, string name), MethodDefinition>();
Check(hooks.Count == 44, $"unique game methods targeted by this release: {hooks.Count}");
foreach (var key in hooks.OrderBy(h => h.type).ThenBy(h => h.name))
{
    var hits = game.Types.Where(t => t.Name == key.type).SelectMany(t => t.Methods)
        .Where(m => m.Name == key.name).ToArray();
    bool valid = hits.Length == 1 && hits[0].HasBody && !hits[0].IsStatic;
    Check(valid, key.type + "." + key.name);
    if (valid) methods.Add(key, hits[0]);
}
var contacts=File.ReadAllText("src/Contacts.cs").Split("private static void Prefix")[0];
foreach(Match m in Regex.Matches(contacts,@"(?<="")\w+(?:\.\w+)?(?="")"))
{
    if(m.Value=="OnCollideWithPlayer") continue;
    var spec=m.Value.Split('.');
    string name=spec.Length>1?spec[1]:"OnCollideWithPlayer";
    string type=spec[0];
    if(type=="DamagePlayerFromOtherClientClientRpc"){name=type;type=player;}
    var hits=game.Types.Where(t=>t.Name==type).SelectMany(t=>t.Methods).Where(x=>x.Name==name && x.HasBody).ToArray();
    Check(hits.Length==1,type+"."+name);
    if(hits.Length==1) methods[(type,name)]=hits[0];
}
if (errors > 0) return 1;
var saving=methods[("GameNetworkManager","SaveItemsInShip")].Body.Instructions;
Check(saving.Count(i=>i.Operand is MethodReference m && m.Name=="get_transform" &&
    i.Previous.OpCode==OpCodes.Ldelem_Ref && i.Next.Operand is MethodReference pos && pos.Name=="get_position")==1,
    "one cargo capture per stored position");
var loading=methods[("StartOfRound","LoadShipGrabbableItems")].Body.Instructions;
Check(loading.Select((op,i)=>(op,i)).Count(x=>x.i>=6 && x.op.Operand is GenericInstanceMethod m &&
    m.Name=="GetComponent" && m.GenericArguments[0].Name=="GrabbableObject" &&
    loading[x.i-5].OpCode==OpCodes.Ldelem_Any && loading[x.i-6].OpCode==OpCodes.Ldloc_S)==1,
    "restored grabbable uses the saved position index");
var delivery=methods[("ItemDropship","OpenShipDoorsOnServer")].Body.Instructions;
var prefab=delivery.FirstOrDefault(x=>x.Operand is FieldReference f && f.Name=="spawnPrefab");
var spawn=delivery.FirstOrDefault(x=>x.Operand is MethodReference m && m.Name=="Spawn" && m.DeclaringType.Name=="NetworkObject");
Check(prefab!=null && spawn!=null && prefab.Offset<spawn.Offset && spawn.Next.OpCode==OpCodes.Ldloc_2,
    "dropship loads ordered prefab then spawned object");
Argument(player,"DamagePlayerFromOtherClientClientRpc",1,"Vector3");
Argument("MaskedPlayerEnemy","HitEnemy",1,"PlayerControllerB");
Argument(player,"DamagePlayer",6,"Vector3");
Argument(player,"DamagePlayerFromOtherClientClientRpc",2,"Int32");
Argument("ShotgunItem","ShootGun",0,"Vector3");
Argument("ShotgunItem","ShootGun",1,"Vector3");
void Argument(string type, string name, int slot, string expected)
{
    var parameters = methods[(type, name)].Parameters;
    Check(parameters.Count > slot && parameters[slot].ParameterType.Name == expected,
        $"{type}.{name} __{slot} = {expected}");
}
Argument(player,"KillPlayer",0,"Vector3");
Argument(player,"KillPlayer",1,"Boolean");
Argument(player,"KillPlayer",2,"CauseOfDeath");
Argument(player,"KillPlayer",3,"Int32");
Argument(player,"KillPlayer",4,"Vector3");
Argument(player,"KillPlayer",5,"Boolean");
Argument(player,"NextItemSlot",0,"Boolean");
Argument(player,"SwitchToItemSlot",0,"Int32");
Argument(player,"SwitchToItemSlot",1,grab);
Argument(player,"SwitchToSlotServerRpc",0,"Int32");
Check(methods[(player,"FirstEmptyItemSlot")].Body.Instructions.Any(i => i.Operand is sbyte v && v == 50), "utility slot 50");
Argument(player, "DamagePlayer", 3, "CauseOfDeath");
Argument(player, "DamagePlayer", 5, "Boolean");
Argument(player, "FirstEmptyItemSlot", 0, grab);
Argument(coil, "PlayerHasHorizontalLOS", 0, player);
Argument(grab, "UseItemOnClient", 0, "Boolean");
Argument(grab, "ItemInteractLeftRightOnClient", 0, "Boolean");
Argument(bag, "TryAddObjectToBag", 0, grab);
Check(methods[(player,"FirstEmptyItemSlot")].ReturnType.Name == "Int32", "grab returns slot number");
Check(methods[(coil,"PlayerHasHorizontalLOS")].ReturnType.Name == "Boolean" &&
    methods[(player,"HasLineOfSightToPosition")].ReturnType.Name == "Boolean", "both sight results are Boolean");

void Reads(string type, string name, string field, string dataType = "Single")
{
    int count = methods[(type,name)].Body.Instructions.Count(i => i.OpCode.Code == Code.Ldfld &&
        i.Operand is FieldReference f && f.DeclaringType.Name == player && f.Name == field && f.FieldType.Name == dataType);
    Check(count > 0, $"{type}.{name} reads {field} ({count})");
}
Reads(player,"Update","movementSpeed");
Reads(player,"Update","sprintMultiplier");
Reads(player,"Update","carryWeight");
Reads(player,"LateUpdate","carryWeight");
Reads(player,"LateUpdate","isSprinting","Boolean");
Reads("HUDManager","UpdateWeightCounter","carryWeight");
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
