using IgnoresAccessChecksToGenerator.Tasks;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Mono.Cecil;

namespace IgnoresAccessChecksToGenerator.Tasks.Test;

[TestClass]
public class PublicizeInternalsTests
{
    [TestMethod]
    public void BuildAttributeFileContent_DefaultBehavior_EmitsAttributeDefinition()
    {
        var content = PublicizeInternals.BuildAttributeFileContent(["TestAssembly"], omitAttributeDefinition: false);

        StringAssert.Contains(content, "class IgnoresAccessChecksToAttribute");
        StringAssert.Contains(content, "[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo(\"TestAssembly\")]");
    }

    [TestMethod]
    public void BuildAttributeFileContent_OmitAttributeDefinition_DoesNotEmitAttributeClass()
    {
        var content = PublicizeInternals.BuildAttributeFileContent(["TestAssembly"], omitAttributeDefinition: true);

        Assert.IsFalse(content.Contains("class IgnoresAccessChecksToAttribute"));
        StringAssert.Contains(content, "[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo(\"TestAssembly\")]");
    }

    [TestMethod]
    public void BuildAttributeFileContent_MultipleAssemblies_EmitsAllAssemblyAttributes()
    {
        var content = PublicizeInternals.BuildAttributeFileContent(["Assembly1", "Assembly2"], omitAttributeDefinition: false);

        StringAssert.Contains(content, "[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo(\"Assembly1\")]");
        StringAssert.Contains(content, "[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo(\"Assembly2\")]");
        StringAssert.Contains(content, "class IgnoresAccessChecksToAttribute");
    }

    [TestMethod]
    public void BuildAttributeFileContent_MultipleAssembliesOmitDefinition_EmitsAllAssemblyAttributesWithoutClass()
    {
        var content = PublicizeInternals.BuildAttributeFileContent(["Assembly1", "Assembly2"], omitAttributeDefinition: true);

        StringAssert.Contains(content, "[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo(\"Assembly1\")]");
        StringAssert.Contains(content, "[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo(\"Assembly2\")]");
        Assert.IsFalse(content.Contains("class IgnoresAccessChecksToAttribute"));
    }

    [TestMethod]
    public void Execute_PublicizedAssembly_HasDifferentDeterministicMvid()
    {
        var sourcePath = typeof(PublicizeInternals).Assembly.Location;
        var assemblyName = Path.GetFileNameWithoutExtension(sourcePath);
        var outputDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        try
        {
            Guid RunTask()
            {
                var task = new PublicizeInternals
                {
                    BuildEngine = new FakeBuildEngine(),
                    SourceReferences = [new TaskItem(sourcePath)],
                    AssemblyNames = [new TaskItem(assemblyName)],
                    IntermediateOutputPath = outputDir,
                    GeneratedCodeFilePath = Path.Combine(outputDir, "IgnoresAccessChecksTo.cs"),
                };
                Assert.IsTrue(task.Execute());

                using var publicized = ModuleDefinition.ReadModule(Path.Combine(outputDir, Path.GetFileName(sourcePath)));
                return publicized.Mvid;
            }

            Guid originalMvid;
            using (var original = ModuleDefinition.ReadModule(sourcePath))
            {
                originalMvid = original.Mvid;
            }

            var first = RunTask();
            var second = RunTask();

            Assert.AreNotEqual(originalMvid, first);
            Assert.AreEqual(first, second);
        }
        finally
        {
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    [TestMethod]
    [DataRow(true, new[] { "SupportedOSPlatform(windows)" })]
    [DataRow(false, new string[0])]
    public void Execute_ImplementationAssembly_TakesPlatformAttributesFromReference(bool hasReference, string[] expected)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var implementation = CreateWithPlatform(Path.Combine(dir, "impl"), "Lib", "unix");
            var reference = CreateWithPlatform(Path.Combine(dir, "ref"), "Lib", "windows");
            var output = Path.Combine(dir, "out");

            var task = new PublicizeInternals
            {
                BuildEngine = new FakeBuildEngine(),
                SourceReferences = [new TaskItem(implementation, new Dictionary<string, string>
                {
                    [ResolveImplementationReferences.ImplementationMetadata] = "true",
                    [ResolveImplementationReferences.ReferenceAssemblyMetadata] = hasReference ? reference : "",
                })],
                AssemblyNames = [new TaskItem("Lib")],
                IntermediateOutputPath = output,
                GeneratedCodeFilePath = Path.Combine(output, "IgnoresAccessChecksTo.cs"),
            };
            Assert.IsTrue(task.Execute());

            using var publicized = AssemblyDefinition.ReadAssembly(Path.Combine(output, "Lib.dll"));
            var actual = publicized.CustomAttributes
                .Where(a => a.AttributeType.Name.EndsWith("OSPlatformAttribute"))
                .Select(a => $"{a.AttributeType.Name[..^"Attribute".Length]}({a.ConstructorArguments[0].Value})");
            CollectionAssert.AreEqual(expected, actual.ToArray());
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static string CreateWithPlatform(string dir, string name, string platform)
    {
        var assembly = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(name, new Version(1, 0)), name, ModuleKind.Dll);
        var module = assembly.MainModule;
        var attributeType = new TypeReference("System.Runtime.Versioning", "SupportedOSPlatformAttribute", module, module.TypeSystem.CoreLibrary);
        var constructor = new MethodReference(".ctor", module.TypeSystem.Void, attributeType) { HasThis = true };
        constructor.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
        assembly.CustomAttributes.Add(new CustomAttribute(constructor) { ConstructorArguments = { new CustomAttributeArgument(module.TypeSystem.String, platform) } });

        var path = Path.Combine(Directory.CreateDirectory(dir).FullName, name + ".dll");
        assembly.Write(path);
        return path;
    }

    private sealed class FakeBuildEngine : IBuildEngine
    {
        public bool ContinueOnError => false;
        public int LineNumberOfTaskNode => 0;
        public int ColumnNumberOfTaskNode => 0;
        public string ProjectFileOfTaskNode => "";

        public bool BuildProjectFile(string projectFileName, string[] targetNames, System.Collections.IDictionary globalProperties, System.Collections.IDictionary targetOutputs) => true;
        public void LogCustomEvent(CustomBuildEventArgs e) { }
        public void LogErrorEvent(BuildErrorEventArgs e) { }
        public void LogMessageEvent(BuildMessageEventArgs e) { }
        public void LogWarningEvent(BuildWarningEventArgs e) { }
    }
}

[TestClass]
public class TypeExclusionsTests
{
    [TestMethod]
    public void GlobalExclusion_AppliesToAllAssemblies()
    {
        var exclusions = new PublicizeInternals.TypeExclusions();
        exclusions.Add("Namespace.TypeName", assemblyName: "");

        Assert.IsTrue(exclusions.IsExcluded("AssemblyA", "Namespace.TypeName"));
        Assert.IsTrue(exclusions.IsExcluded("AssemblyB", "Namespace.TypeName"));
    }

    [TestMethod]
    public void AssemblyScopedExclusion_AppliesOnlyToThatAssembly()
    {
        var exclusions = new PublicizeInternals.TypeExclusions();
        exclusions.Add("Namespace.TypeName", assemblyName: "AssemblyA");

        Assert.IsTrue(exclusions.IsExcluded("AssemblyA", "Namespace.TypeName"));
        Assert.IsFalse(exclusions.IsExcluded("AssemblyB", "Namespace.TypeName"));
    }

    [TestMethod]
    public void AssemblyScopedExclusion_IsCaseInsensitive()
    {
        var exclusions = new PublicizeInternals.TypeExclusions();
        exclusions.Add("Namespace.TypeName", assemblyName: "AssemblyA");

        Assert.IsTrue(exclusions.IsExcluded("assemblya", "namespace.typename"));
    }

    [TestMethod]
    public void UnknownType_IsNotExcluded()
    {
        var exclusions = new PublicizeInternals.TypeExclusions();
        exclusions.Add("Namespace.TypeName", assemblyName: "AssemblyA");

        Assert.IsFalse(exclusions.IsExcluded("AssemblyA", "Namespace.OtherType"));
    }

    [TestMethod]
    public void EmptyTypeName_IsIgnored()
    {
        var exclusions = new PublicizeInternals.TypeExclusions();
        exclusions.Add("", assemblyName: "AssemblyA");

        Assert.IsFalse(exclusions.IsExcluded("AssemblyA", ""));
    }
}
