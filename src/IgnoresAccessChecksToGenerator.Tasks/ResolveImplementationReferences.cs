using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Mono.Cecil;

#nullable disable

namespace IgnoresAccessChecksToGenerator.Tasks
{
    /// <summary>
    /// Replaces reference assemblies with their implementation counterparts so that implementation-only
    /// assemblies (e.g. System.Private.CoreLib) can be compiled against. Only the references whose types
    /// would otherwise be defined twice are swapped; the rest stay as reference assemblies.
    /// </summary>
    public class ResolveImplementationReferences : Microsoft.Build.Utilities.Task
    {
        internal const string ImplementationMetadata = "IgnoresAccessChecksToImplementation";
        internal const string ReferenceAssemblyMetadata = "IgnoresAccessChecksToReferenceAssembly";

        [Required]
        public ITaskItem[] References { get; set; }

        [Required]
        public ITaskItem[] ImplementationAssemblies { get; set; }

        [Required]
        public ITaskItem[] AssemblyNames { get; set; }

        [Output]
        public ITaskItem[] ReferencesToRemove { get; set; }

        [Output]
        public ITaskItem[] ReferencesToAdd { get; set; }

        public override bool Execute()
        {
            var implementations = ImplementationAssemblies.ToDictionary(i => Path.GetFileNameWithoutExtension(i.ItemSpec), i => i.ItemSpec, StringComparer.OrdinalIgnoreCase);
            var references = References
                .Where(r => implementations.ContainsKey(Path.GetFileNameWithoutExtension(r.ItemSpec)))
                .ToDictionary(r => Path.GetFileNameWithoutExtension(r.ItemSpec), r => r.ItemSpec, StringComparer.OrdinalIgnoreCase);
            var seeds = AssemblyNames.Select(n => n.ItemSpec).Where(implementations.ContainsKey);

            var used = Resolve(seeds, implementations, references);

            ReferencesToRemove = References.Where(r => used.Contains(Path.GetFileNameWithoutExtension(r.ItemSpec))).ToArray();
            ReferencesToAdd = used.Where(implementations.ContainsKey).Select(n => (ITaskItem)new TaskItem(implementations[n], new Dictionary<string, string>
            {
                [ImplementationMetadata] = "true",
                [ReferenceAssemblyMetadata] = references.TryGetValue(n, out var reference) ? reference : "",
            })).ToArray();
            Log.LogMessageFromText($"Using {ReferencesToAdd.Length} implementation assemblies in place of {ReferencesToRemove.Length} references", MessageImportance.Normal);
            return true;
        }

        /// <summary>
        /// Starting from <paramref name="seeds"/>, follows type forwarders and swaps every reference assembly that
        /// defines a type also defined by an implementation assembly in use, until no duplicates remain.
        /// </summary>
        /// <returns>The names of the implementation assemblies to compile against.</returns>
        internal static HashSet<string> Resolve(IEnumerable<string> seeds, IReadOnlyDictionary<string, string> implementations, IReadOnlyDictionary<string, string> references)
        {
            var used = new HashSet<string>(seeds, StringComparer.OrdinalIgnoreCase);
            var pending = new Queue<string>(used);
            var implementationTypes = new HashSet<string>(StringComparer.Ordinal);
            var referenceTypes = references.ToDictionary(r => r.Key, r => ReadPublicTypes(r.Value).Types, StringComparer.OrdinalIgnoreCase);

            while (pending.Count > 0)
            {
                while (pending.Count > 0)
                {
                    if (!implementations.TryGetValue(pending.Dequeue(), out var path))
                    {
                        continue;
                    }

                    var (types, forwardedTo) = ReadPublicTypes(path);
                    implementationTypes.UnionWith(types);
                    foreach (var name in forwardedTo.Where(used.Add))
                    {
                        pending.Enqueue(name);
                    }
                }

                foreach (var name in referenceTypes.Where(r => !used.Contains(r.Key) && r.Value.Overlaps(implementationTypes)).Select(r => r.Key).ToList())
                {
                    used.Add(name);
                    pending.Enqueue(name);
                }
            }

            return used;
        }

        private static (HashSet<string> Types, HashSet<string> ForwardedTo) ReadPublicTypes(string path)
        {
            using var module = ModuleDefinition.ReadModule(path);
            return (
                new HashSet<string>(module.Types.Where(t => t.IsPublic).Select(t => t.FullName), StringComparer.Ordinal),
                new HashSet<string>(module.ExportedTypes.Where(t => t.IsForwarder).Select(t => t.Scope.Name), StringComparer.OrdinalIgnoreCase));
        }
    }
}
