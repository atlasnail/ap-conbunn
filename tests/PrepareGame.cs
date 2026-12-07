using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;

string game = Path.GetFullPath(args[0]), saves = Path.GetFullPath(args[1]);
if (!game.Contains(Path.DirectorySeparatorChar + ".test-work" + Path.DirectorySeparatorChar) ||
    !saves.StartsWith(game + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Only this repository's disposable game and inside-game saves may be patched.");
Directory.CreateDirectory(saves);
foreach (string relative in new[] { "ConbunnCardboard_Data/Managed/Assembly-CSharp.dll", "ConbunnCardboard_Data/Managed/Assembly-CSharp-firstpass.dll",
    "BepInEx/plugins/ConbunnArchipelago/ConbunnArchipelago.dll" })
{
    string path = Path.Combine(game, relative);
    using var assembly = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { InMemory = true });
    int redirected = 0;
    foreach (var type in assembly.MainModule.Types.SelectMany(Flatten))
    foreach (var method in type.Methods.Where(m => m.HasBody))
    foreach (var instruction in method.Body.Instructions)
        if (instruction.Operand is MethodReference r && r.FullName == "System.String UnityEngine.Application::get_persistentDataPath()")
        { instruction.OpCode = OpCodes.Ldstr; instruction.Operand = saves; redirected++; }
    var steam = assembly.MainModule.Types.FirstOrDefault(t => t.Name == "SteamIntegration");
    if (steam != null)
        foreach (var method in steam.Methods.Where(m => new[] { "Start", "PrintYourName", "Update", "OnApplicationQuit", "IsThisAchievementUnlocked", "UnlockAchievement", "ClearAchievementStatus" }.Contains(m.Name)))
        {
            if (method.ReturnType.FullName != "System.Void") throw new Exception("Unexpected Steam method signature");
            method.Body.Instructions.Clear(); method.Body.ExceptionHandlers.Clear(); method.Body.Variables.Clear();
            method.Body.GetILProcessor().Append(Instruction.Create(OpCodes.Ret));
        }
    assembly.Write(path);
    Console.WriteLine(relative + ": redirected " + redirected + "; Steam disabled=" + (steam != null));
}
static IEnumerable<TypeDefinition> Flatten(TypeDefinition type)
{ yield return type; foreach (var nested in type.NestedTypes.SelectMany(Flatten)) yield return nested; }
