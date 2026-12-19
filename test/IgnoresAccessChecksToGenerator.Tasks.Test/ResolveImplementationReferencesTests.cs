using Mono.Cecil;

namespace IgnoresAccessChecksToGenerator.Tasks.Test;

[TestClass]
public class ResolveImplementationReferencesTests
{
    private string _dir = null!;

    [TestInitialize]
    public void Initialize() => _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_dir, recursive: true);

    [TestMethod]
    public void Resolve_SwapsOnlyReferencesOverlappingImplementation()
    {
        // Mirrors the framework layout: the reference assemblies define types that are implemented in Private.CoreLib
        // (and Private.Uri), while the implementation facades forward to them.
        var implementations = new Dictionary<string, string>
        {
            ["Private.CoreLib"] = Create("impl", "Private.CoreLib", defines: ["N.Object", "N.List", "N.Internal"]),
            ["Private.Uri"] = Create("impl", "Private.Uri", defines: ["N.Uri"]),
            ["Runtime"] = Create("impl", "Runtime", forwards: [("N.Object", "Private.CoreLib"), ("N.Uri", "Private.Uri")]),
            ["Collections"] = Create("impl", "Collections", forwards: [("N.List", "Private.CoreLib")]),
            ["Console"] = Create("impl", "Console", defines: ["N.Console"]),
        };
        var references = new Dictionary<string, string>
        {
            ["Runtime"] = Create("ref", "Runtime", defines: ["N.Object", "N.Uri"]),
            ["Collections"] = Create("ref", "Collections", defines: ["N.List"]),
            ["Console"] = Create("ref", "Console", defines: ["N.Console"]),
        };

        var used = ResolveImplementationReferences.Resolve(["Private.CoreLib"], implementations, references);

        CollectionAssert.AreEquivalent(new[] { "Private.CoreLib", "Private.Uri", "Runtime", "Collections" }, used.ToArray());
    }

    [TestMethod]
    public void Resolve_SeedInReferences_IsSwapped()
    {
        var implementations = new Dictionary<string, string> { ["Console"] = Create("impl", "Console", defines: ["N.Console", "N.ConsoleInternal"]) };
        var references = new Dictionary<string, string> { ["Console"] = Create("ref", "Console", defines: ["N.Console"]) };

        var used = ResolveImplementationReferences.Resolve(["Console"], implementations, references);

        CollectionAssert.AreEquivalent(new[] { "Console" }, used.ToArray());
    }

    private string Create(string kind, string name, string[]? defines = null, (string Type, string Assembly)[]? forwards = null)
    {
        var assembly = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(name, new Version(1, 0)), name, ModuleKind.Dll);
        var module = assembly.MainModule;
        foreach (var type in defines ?? [])
        {
            var dot = type.LastIndexOf('.');
            module.Types.Add(new TypeDefinition(type[..dot], type[(dot + 1)..], TypeAttributes.Public | TypeAttributes.Interface | TypeAttributes.Abstract));
        }

        foreach (var (type, target) in forwards ?? [])
        {
            var reference = module.AssemblyReferences.FirstOrDefault(r => r.Name == target);
            if (reference == null)
            {
                reference = new AssemblyNameReference(target, new Version(1, 0));
                module.AssemblyReferences.Add(reference);
            }

            var dot = type.LastIndexOf('.');
            module.ExportedTypes.Add(new ExportedType(type[..dot], type[(dot + 1)..], module, reference) { IsForwarder = true });
        }

        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(_dir, kind)).FullName, name + ".dll");
        assembly.Write(path);
        return path;
    }
}
