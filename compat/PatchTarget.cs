using Mono.Cecil;
using Mono.Cecil.Cil;

// Work on the actual release assembly. No game code, attributes or patch factories are executed.
internal sealed record PatchTarget(string Type, string Name, string Stage, MethodDefinition Handler)
{
    private static bool IsHarmony(CustomAttribute a, string name) =>
        a.AttributeType.FullName == "HarmonyLib.Harmony" + name;

    private static (string? type, string? method) Target(ICustomAttributeProvider owner)
    {
        string? type = null, name = null;
        foreach (var a in owner.CustomAttributes.Where(a => IsHarmony(a, "Patch")))
        foreach (var arg in a.ConstructorArguments)
        {
            switch (arg.Value)
            {
                case TypeReference t when type == null: type = t.FullName; break;
                case string s when name == null: name = s; break;
                default: throw new InvalidDataException($"Unsupported Harmony overload selector on {owner}");
            }
        }
        return (type, name);
    }

    private static string? StageOf(MethodDefinition method)
    {
        string[] stages = ["Prefix", "Postfix", "Finalizer", "Transpiler"];
        return stages.SingleOrDefault(s => method.Name == s || method.CustomAttributes.Any(a => IsHarmony(a, s)));
    }

    public static IEnumerable<PatchTarget> Discover(ModuleDefinition plugin)
    {
        foreach (var owner in plugin.GetTypes())
        {
            if (owner.Methods.Any(m => m.HasBody && m.Body.Instructions.Any(i => i.Operand is MethodReference
                { DeclaringType.FullName: "HarmonyLib.Harmony", Name: "Patch" })))
                throw new InvalidDataException($"Manual Harmony.Patch in {owner} needs a selector check");

            bool patch = owner.CustomAttributes.Any(a => IsHarmony(a, "Patch"));
            if (owner.CustomAttributes.Any(a => IsHarmony(a, "PatchAll")) ||
                owner.Methods.Any(m => m.Name == "TargetMethod" || m.CustomAttributes.Any(a => IsHarmony(a, "TargetMethod"))))
                throw new InvalidDataException($"Unsupported Harmony factory on {owner}");
            if (!patch)
            {
                if (owner.Methods.Any(m => m.CustomAttributes.Any(a => IsHarmony(a, "Patch"))))
                    throw new InvalidDataException($"HarmonyPatch method without class registration on {owner}");
                continue;
            }

            var (ownerType, ownerName) = Target(owner);
            var factory = owner.Methods.SingleOrDefault(m => m.Name == "TargetMethods" ||
                m.CustomAttributes.Any(a => IsHarmony(a, "TargetMethods")));
            var dynamicTargets = factory == null ? null : FactoryTargets(factory).ToArray();
            if (dynamicTargets is { Length: 0 }) throw new InvalidDataException($"Empty selector on {owner}");
            int handlers = 0;
            foreach (var method in owner.Methods)
            {
                var stage = StageOf(method);
                if (stage == null)
                {
                    if (method.CustomAttributes.Any(a => IsHarmony(a, "Patch")))
                        throw new InvalidDataException($"Unrecognized patch handler {method}");
                    continue;
                }

                handlers++;
                var (type, name) = Target(method);
                type ??= ownerType;
                name ??= ownerName;
                if (dynamicTargets != null && type == null && name == null)
                {
                    foreach (var target in dynamicTargets)
                        yield return new(target.type, target.method, stage, method);
                }
                else if (dynamicTargets == null && type != null && name != null)
                    yield return new(type, name, stage, method);
                else throw new InvalidDataException($"Unresolved or conflicting target on {method}");
            }
            if (handlers == 0) throw new InvalidDataException($"No patch handlers on {owner}");
        }
    }

    // Each yield writes <>2__current in the generated MoveNext. Check each group independently,
    // including optional targets skipped by TargetMethods when a game member is absent.
    private static IEnumerable<(string type, string method)> FactoryTargets(MethodDefinition factory)
    {
        var iterator = factory.CustomAttributes.SingleOrDefault(a =>
            a.AttributeType.FullName == "System.Runtime.CompilerServices.IteratorStateMachineAttribute");
        if (iterator?.ConstructorArguments[0].Value is not TypeDefinition machine)
            throw new InvalidDataException($"Unsupported iterator {factory}");
        var il = machine.Methods.Single(m => m.Name == "MoveNext").Body.Instructions;
        var group = new List<Instruction>();
        foreach (var instruction in il)
        {
            group.Add(instruction);
            if (instruction.OpCode != OpCodes.Stfld || instruction.Operand is not FieldReference { Name: "<>2__current" })
                continue;
            var names = group.Where(i => i.OpCode == OpCodes.Ldstr && i.Next.OpCode == OpCodes.Stelem_Ref)
                .Select(i => (string)i.Operand).ToArray();
            var literals = group.Where(i => i.OpCode == OpCodes.Ldstr && i.Next.OpCode != OpCodes.Stelem_Ref)
                .Select(i => (string)i.Operand).ToArray();
            var types = group.Where(i => i.OpCode == OpCodes.Ldtoken).Select(i => (TypeReference)i.Operand).ToArray();
            bool Calls(string owner, string method) => group.Any(i => i.Operand is MethodReference m &&
                m.DeclaringType.FullName == owner && m.Name == method);

            if (Calls("HarmonyLib.AccessTools", "Method") || Calls("HarmonyLib.AccessTools", "DeclaredMethod"))
            {
                if (types.Length != 1 || (names.Length > 0 ? literals.Length != 0 : literals.Length != 1))
                    throw new InvalidDataException($"Unrecognized method list in {factory}");
                foreach (var name in names.Length > 0 ? names : literals)
                    yield return (types[0].FullName, name);
            }
            else if (names.Length > 0 && literals.Length == 1 && Calls("System.Type", "GetMethod"))
            {
                foreach (var type in names) yield return (type, literals[0]);
            }
            else if (names.Length > 0 && literals.Length == 0 && Calls("HarmonyLib.AccessTools", "GetDeclaredMethods"))
            {
                foreach (var pair in names)
                {
                    var split = pair.IndexOf('.');
                    if (split <= 0) throw new InvalidDataException($"Invalid member {pair} in {factory}");
                    yield return (pair[..split], pair[(split + 1)..]);
                }
            }
            else throw new InvalidDataException($"Unrecognized yield at IL_{instruction.Offset:X4} in {factory}");
            group.Clear();
        }
    }

    private static string Element(TypeReference type) =>
        (type is ByReferenceType r ? r.ElementType : type).FullName;

    public IEnumerable<string> Issues(MethodDefinition original)
    {
        const string instructions = "System.Collections.Generic.IEnumerable`1<HarmonyLib.CodeInstruction>";
        if (!Handler.IsStatic || !Handler.HasBody) yield return "handler is not a static method with IL";
        if (Stage == "Transpiler")
        {
            if (Handler.ReturnType.FullName != instructions ||
                Handler.Parameters.Count(p => p.ParameterType.FullName == instructions) != 1 ||
                Handler.Parameters.Any(p => p.ParameterType.FullName is not
                    (instructions or "System.Reflection.Emit.ILGenerator" or "System.Reflection.MethodBase")))
                yield return "unexpected transpiler signature";
            yield break;
        }
        if (Handler.ReturnType.FullName != "System.Void" &&
            !(Stage == "Prefix" && Handler.ReturnType.FullName == "System.Boolean"))
            yield return "unexpected handler return type";

        foreach (var p in Handler.Parameters)
        {
            // Harmony can pass a value argument by reference to a patch and vice versa.
            var name = p.Name;
            string? expected;
            if (name == "__instance") expected = original.IsStatic ? null : original.DeclaringType.FullName;
            else if (name == "__result") expected = Element(original.ReturnType);
            else if (name == "__originalMethod") expected = "System.Reflection.MethodBase";
            else if (name == "__args") expected = "System.Object[]";
            else if (name == "__state")
            {
                var state = Handler.DeclaringType.Methods.Where(m => StageOf(m) == "Prefix")
                    .SelectMany(m => m.Parameters).SingleOrDefault(x => x.Name == name && x.ParameterType.IsByReference);
                expected = state == null ? null : Element(state.ParameterType);
            }
            else if (name.StartsWith("___", StringComparison.Ordinal))
            {
                var field = original.DeclaringType.Fields.SingleOrDefault(f => f.Name == name[3..]);
                expected = field == null || (!field.IsStatic && original.IsStatic) ? null : field.FieldType.FullName;
            }
            else
            {
                var argument = name.StartsWith("__", StringComparison.Ordinal) && int.TryParse(name.AsSpan(2), out int n)
                    ? original.Parameters.ElementAtOrDefault(n)
                    : original.Parameters.SingleOrDefault(a => a.Name == name);
                expected = argument == null ? null : Element(argument.ParameterType);
            }
            if (Element(p.ParameterType) != expected)
                yield return $"{name} expects {p.ParameterType.FullName}, available {expected ?? "<missing>"}";
        }
    }
}
