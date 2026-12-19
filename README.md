# IgnoresAccessChecksTo Generator (MSBuild)

[![NuGet](https://img.shields.io/nuget/v/IgnoresAccessChecksToGenerator.svg?style=flat-square)](https://www.nuget.org/packages/IgnoresAccessChecksToGenerator)

The `IgnoresAccessChecksToAttribute` is the reverse of the `InternalsVisibleToAttribute` - it allows an assembly to declare assemblies whose internals would be visible to it. The attribute class isn't declared in the BCL but is recognized by the CLR (Desktop >= 4.6 and Core), i.e. you can declare it in your code and it would work.

Since there's currently no compiler support for this attribute (I've [submitted a PR](https://github.com/dotnet/roslyn/pull/20870) to Roslyn), this package can be used as a workaround. It **generates reference assemblies where all the internal types & members become public**, and adds a C# file with the attribute and its instances.

Each generated reference assembly is given a new, deterministic module version ID (MVID), computed from its contents. This prevents IDEs that cache metadata by MVID (such as Rider/ReSharper) from confusing the publicized assembly with the original one, which could otherwise cause intermittent false "inaccessible due to its protection level" errors.

## Usage

Just add the package and define `IgnoresAccessChecksTo` items with the assemblies you need access to.

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <ItemGroup>
    <IgnoresAccessChecksTo Include="AssemblyToGrantAccessTo1" />
    <IgnoresAccessChecksTo Include="AssemblyToGrantAccessTo2" />
    <IgnoresAccessChecksToExcludeTypeName Include="Namespace.TypeName" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="IgnoresAccessChecksToGenerator" Version="2.0.0" PrivateAssets="All" />
  </ItemGroup>

</Project>
```

### Excluding types

Use `IgnoresAccessChecksToExcludeTypeName` to keep specific types from being publicized. By default an exclusion applies to every assembly being processed. To scope an exclusion to a single assembly, add the `Assembly` metadata:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <ItemGroup>
    <IgnoresAccessChecksTo Include="AssemblyToGrantAccessTo1" />
    <IgnoresAccessChecksTo Include="AssemblyToGrantAccessTo2" />

    <!-- Excluded from every processed assembly -->
    <IgnoresAccessChecksToExcludeTypeName Include="Namespace.TypeName" />

    <!-- Excluded only from AssemblyToGrantAccessTo1 -->
    <IgnoresAccessChecksToExcludeTypeName Include="Namespace.OtherTypeName" Assembly="AssemblyToGrantAccessTo1" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="IgnoresAccessChecksToGenerator" Version="2.0.0" PrivateAssets="All" />
  </ItemGroup>

</Project>
```

### Omitting the attribute definition

When set to `true`, the generator will not emit the `IgnoresAccessChecksToAttribute` class definition in the generated file. This is useful when you already have the attribute defined elsewhere in your project (for example, when multiple packages use the same attribute).

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <IgnoresAccessChecksToOmitAttributeDefinition>true</IgnoresAccessChecksToOmitAttributeDefinition>
  </PropertyGroup>

  <ItemGroup>
    <IgnoresAccessChecksTo Include="AssemblyToGrantAccessTo" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="IgnoresAccessChecksToGenerator" Version="2.0.0" PrivateAssets="All" />
  </ItemGroup>

</Project>
```

### Accessing .NET framework internals

The framework's reference assemblies (`System.Runtime`, `System.Console`, etc.) contain no internals, and implementation-only assemblies such as `System.Private.CoreLib` aren't referenced at all. To access their internals, the generator compiles against the implementation assemblies from the runtime pack (`Microsoft.NETCore.App.Runtime.<rid>`), which it restores on first build. Only the references that would otherwise conflict with them are swapped; the rest remain reference assemblies.

This is enabled automatically for `System.Private.*` assemblies:

```xml
<ItemGroup>
  <IgnoresAccessChecksTo Include="System.Private.CoreLib" />
</ItemGroup>
```

For other framework assemblies, enable it explicitly (or set it to `false` to disable it):

```xml
<PropertyGroup>
  <IgnoresAccessChecksToUseRuntimePack>true</IgnoresAccessChecksToUseRuntimePack>
</PropertyGroup>

<ItemGroup>
  <IgnoresAccessChecksTo Include="System.Console" />
</ItemGroup>
```

The runtime pack matches the project's `RuntimeIdentifier`, or the build machine's when none is set. Framework internals differ between runtime versions and operating systems, so the resulting code is only guaranteed to work on the runtime it was compiled against.

### Using with project references

If you want to ignore access checks to an assembly coming from a `ProjectReference` instead of a `PackageReference`, you'll need to set the `CompileUsingReferenceAssemblies` property to `false`.

```xml
<PropertyGroup>
  <CompileUsingReferenceAssemblies>false</CompileUsingReferenceAssemblies>
</PropertyGroup>
```
