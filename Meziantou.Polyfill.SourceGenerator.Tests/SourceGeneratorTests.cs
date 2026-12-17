using System.Collections.Concurrent;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit.Sdk;

namespace Meziantou.Polyfill.SourceGenerator.Tests;

public sealed class SourceGeneratorTests
{
    private const string LatestDotnetPackageVersion = "11.0.0";
    private const string LatestDotnetTfm = "net11.0";

    [Fact]
    public void PolyfillOptions_Included()
    {
        var options = new PolyfillOptions("T:A;T:B", "");
        Assert.True(options.Include("T:A"));
        Assert.True(options.Include("T:B"));

        Assert.False(options.Include("T:C"));
    }

    [Fact]
    public void PolyfillOptions_Excluded()
    {
        var options = new PolyfillOptions("", "T:A|T:B");
        Assert.False(options.Include("T:A"));
        Assert.False(options.Include("T:B"));

        Assert.True(options.Include("T:C"));
    }

    [Fact]
    public async Task NoCodeGeneratedForLatestFramework()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", LatestDotnetPackageVersion, $"ref/{LatestDotnetTfm}/");
        var result = GenerateFiles("", assemblyLocations: assemblies);
        var generatedFileNames = GetFileNames(result.GeneratorResult).ToArray();

        Assert.Empty(generatedFileNames);
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("", 0)]
    [InlineData("net8.0", 8)]
    [InlineData("net5.0", 5)]
    [InlineData("net10.0", 10)]
    [InlineData("net10.0-windows10.0.19041.0", 10)]
    [InlineData("net10.0|net8.0", 8)]
    [InlineData("net8.0|net10.0", 8)]
    // A framework outside the .NET (Core) family is not comparable with a .NET release, so the whole
    // optimization is disabled as soon as one of them appears.
    [InlineData("netstandard2.0", 0)]
    [InlineData("netstandard2.0|net10.0", 0)]
    [InlineData("net472", 0)]
    [InlineData("netcoreapp3.1", 0)]
    [InlineData("net4.8", 0)]
    [InlineData("garbage", 0)]
    public void PolyfillOptions_MinimumTargetFramework(string? value, int expected)
    {
        var options = new PolyfillOptions(included: null, excluded: null, minimumTargetFramework: value);
        Assert.Equal(expected, options.MinimumDotNetMajorVersion);
    }

    [Fact]
    public async Task MinimumTargetFramework_SkipsPolyfillsAvailableInThatVersion()
    {
        // OrderDescending ships in net7.0, so a consumer that never compiles below net7.0 cannot need it,
        // even when the current compilation (net6.0 here) is missing it.
        const string OrderDescending = "M:System.Linq.Enumerable.OrderDescending``1(System.Collections.Generic.IEnumerable{``0})";
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "6.0.16", "ref/net6.0/");

        var withoutMinimum = GenerateFiles("", assemblyLocations: assemblies, includedPolyfills: OrderDescending);
        Assert.NotEmpty(GetFileNames(withoutMinimum.GeneratorResult));

        var net7Minimum = GenerateFiles("", assemblyLocations: assemblies, includedPolyfills: OrderDescending, minimumTargetFramework: "net7.0");
        Assert.Empty(GetFileNames(net7Minimum.GeneratorResult));

        var net8Minimum = GenerateFiles("", assemblyLocations: assemblies, includedPolyfills: OrderDescending, minimumTargetFramework: "net8.0");
        Assert.Empty(GetFileNames(net8Minimum.GeneratorResult));
    }

    [Fact]
    public async Task MinimumTargetFramework_KeepsPolyfillsNotAvailableInThatVersion()
    {
        const string OrderDescending = "M:System.Linq.Enumerable.OrderDescending``1(System.Collections.Generic.IEnumerable{``0})";
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "6.0.16", "ref/net6.0/");

        var net6Minimum = GenerateFiles("", assemblyLocations: assemblies, includedPolyfills: OrderDescending, minimumTargetFramework: "net6.0");
        Assert.NotEmpty(GetFileNames(net6Minimum.GeneratorResult));

        // The lowest moniker of the list wins
        var multiTargeting = GenerateFiles("", assemblyLocations: assemblies, includedPolyfills: OrderDescending, minimumTargetFramework: "net10.0|net6.0");
        Assert.NotEmpty(GetFileNames(multiTargeting.GeneratorResult));

        // netstandard2.0 is not comparable with a .NET release, so nothing is skipped
        var netStandard = GenerateFiles("", assemblyLocations: assemblies, includedPolyfills: OrderDescending, minimumTargetFramework: "netstandard2.0|net10.0");
        Assert.NotEmpty(GetFileNames(netStandard.GeneratorResult));
    }

    [Fact]
    public async Task MinimumTargetFramework_DoesNotSkipPolyfillsThatNoFrameworkProvides()
    {
        // System.ITupleInternal is internal in every framework, so no minimum target framework can rule
        // it out. It is still not generated here, but only because System.ValueTuple - the polyfill it is
        // conditioned on - is itself ruled out by the minimum target framework.
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETFramework.ReferenceAssemblies.net462", "1.0.3", "");

        var result = GenerateFiles(
            "",
            assemblyLocations: assemblies,
            includedPolyfills: "T:System.ITupleInternal;T:System.ValueTuple",
            generateDebugFile: true,
            minimumTargetFramework: LatestDotnetTfm);

        var content = GetGeneratedFileContent(result.GeneratorResult, "Debug.g.cs");
        Assert.Contains("// T:System.ValueTuple: False (available since net6.0, which the minimum target framework already requires)", content);
        Assert.Contains("// T:System.ITupleInternal: False (conditional dependencies not generated: T:System.ValueTuple", content);
    }

    [Fact]
    public async Task MinimumTargetFramework_IsReportedInTheDebugFile()
    {
        const string OrderDescending = "M:System.Linq.Enumerable.OrderDescending``1(System.Collections.Generic.IEnumerable{``0})";
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "6.0.16", "ref/net6.0/");

        var result = GenerateFiles(
            "",
            assemblyLocations: assemblies,
            includedPolyfills: OrderDescending,
            generateDebugFile: true,
            minimumTargetFramework: "net8.0");

        var content = GetGeneratedFileContent(result.GeneratorResult, "Debug.g.cs");
        Assert.Contains("// MinimumTargetFramework: net8.0", content);
        Assert.Contains("// MinimumDotNetMajorVersion: 8", content);
        Assert.Contains($"// {OrderDescending}: False (available since net7.0, which the minimum target framework already requires)", content);
    }

    [Fact]
    public async Task ExcludedPolyfill()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/");

        var result = GenerateFiles("", assemblyLocations: assemblies);
        Assert.Single(GetFileNames(result.GeneratorResult), file => file.Contains("UnscopedRefAttribute", StringComparison.Ordinal));

        result = GenerateFiles("", assemblyLocations: assemblies, excludedPolyfills: "T:System.Diagnostics.CodeAnalysis.UnscopedRefAttribute");
        Assert.DoesNotContain(GetFileNames(result.GeneratorResult), file => file.Contains("UnscopedRefAttribute", StringComparison.Ordinal));
    }

    [Fact]
    public async Task IncludedPolyfill_Methods()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/");

        var result = GenerateFiles("", assemblyLocations: assemblies);
        Assert.NotEmpty(result.GeneratorResult.GeneratedTrees.Where(t => t.FilePath.Contains("WaitForExitAsync", StringComparison.Ordinal)));

        result = GenerateFiles("", assemblyLocations: assemblies, includedPolyfills: "M:System.Linq.Enumerable.OrderDescending``1(System.Collections.Generic.IEnumerable{``0},System.Collections.Generic.IComparer{``0})");
        var generatedFileNames = GetFileNames(result.GeneratorResult).ToArray();
        Assert.DoesNotContain(generatedFileNames, file => file.Contains("WaitForExitAsync", StringComparison.Ordinal));
        Assert.Contains(generatedFileNames, file => file.Contains("System.Linq.Enumerable.OrderDescending", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ArraySegmentPolyfills_AreSelfContained()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("NETStandard.Library", "2.0.3", "build/");

        GenerateFiles(
            "class Test { void M(System.ArraySegment<int> source, System.ArraySegment<int> destination) => source.CopyTo(destination); }",
            assemblyLocations: assemblies,
            includedPolyfills: "M:System.ArraySegment`1.CopyTo(System.ArraySegment{`0})");
        GenerateFiles(
            "class Test { void M(System.ArraySegment<int> source, int[] destination) => source.CopyTo(destination); }",
            assemblyLocations: assemblies,
            includedPolyfills: "M:System.ArraySegment`1.CopyTo(`0[])");
        GenerateFiles(
            "class Test { void M(System.ArraySegment<int> source, int[] destination) => source.CopyTo(destination, 1); }",
            assemblyLocations: assemblies,
            includedPolyfills: "M:System.ArraySegment`1.CopyTo(`0[],System.Int32)");
        GenerateFiles(
            "class Test { void M(System.ArraySegment<int> source) { var enumerator = source.GetEnumerator(); while (enumerator.MoveNext()) { _ = enumerator.Current; } } }",
            assemblyLocations: assemblies,
            includedPolyfills: "M:System.ArraySegment`1.GetEnumerator");
    }

    [Fact]
    public async Task RuntimeHelpersGetSubArrayPolyfill_ExplicitCall()
    {
        // Use netstandard2.0 so the polyfill is actually generated (GetSubArray ships in .NET Core 3.0+)
        var assemblies = await NuGetHelpers.GetNuGetReferences("NETStandard.Library", "2.0.3", "build/");

        var result = GenerateFiles(
            """
            using System;
            using System.Runtime.CompilerServices;

            public static class Test
            {
                private static readonly int[] Numbers = [0, 10, 20, 30, 40, 50];

                public static int[] RightHalf() => RuntimeHelpers.GetSubArray(Numbers, new Range(Numbers.Length / 2, Index.End));
                public static int[] LeftHalf() => RuntimeHelpers.GetSubArray(Numbers, new Range(Index.Start, new Index(Numbers.Length / 2, fromEnd: true)));
                public static int[] All() => RuntimeHelpers.GetSubArray(Numbers, Range.All);
                public static int[] Empty() => RuntimeHelpers.GetSubArray(Numbers, new Range(2, 2));
                public static object[] Covariant() => RuntimeHelpers.GetSubArray<object>(new string[] { "a", "b", "c" }, new Range(1, 3));
                public static int[] Invalid() => RuntimeHelpers.GetSubArray(new int[] { 1, 2, 3 }, new Range(0, 4));
            }
            """,
            assemblyLocations: assemblies);

        Assert.Single(GetFileNames(result.GeneratorResult), file => file.Contains("RuntimeHelpers.GetSubArray", StringComparison.Ordinal));

        var assembly = global::System.Reflection.Assembly.Load(result.Assembly!);
        var type = assembly.GetType("Test")!;
        Assert.Equal([30, 40, 50], (int[])type.GetMethod("RightHalf")!.Invoke(null, null)!);
        Assert.Equal([0, 10, 20], (int[])type.GetMethod("LeftHalf")!.Invoke(null, null)!);
        Assert.Equal([0, 10, 20, 30, 40, 50], (int[])type.GetMethod("All")!.Invoke(null, null)!);
        Assert.Empty((int[])type.GetMethod("Empty")!.Invoke(null, null)!);

        var covariant = (object[])type.GetMethod("Covariant")!.Invoke(null, null)!;
        Assert.IsType<string[]>(covariant);
        Assert.Equal(["b", "c"], covariant);

        var exception = Assert.Throws<global::System.Reflection.TargetInvocationException>(() => type.GetMethod("Invalid")!.Invoke(null, null));
        Assert.IsType<ArgumentOutOfRangeException>(exception.InnerException);
    }

    [Fact]
    public async Task RuntimeHelpersGetSubArrayPolyfill_ArrayRangeSyntaxIsNotSupported()
    {
        // Known limitation: the compiler needs a real static RuntimeHelpers.GetSubArray to lower array[a..b],
        // and extension members do not satisfy it. If this test starts failing, the limitation is gone
        // and the README should be updated.
        var assemblies = await NuGetHelpers.GetNuGetReferences("NETStandard.Library", "2.0.3", "build/");

        var result = GenerateFiles(
            """
            public static class Test
            {
                public static int[] Slice(int[] a) => a[1..^1];
            }
            """,
            assemblyLocations: assemblies,
            mustCompile: false);

        Assert.Null(result.Assembly);
        Assert.Contains(result.OutputCompilation.GetDiagnostics(TestContext.Current.CancellationToken), d => d.Id == "CS0656" && d.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("GetSubArray", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Path_IsPathFullyQualified_ChecksDriveLetterWithoutOverflow()
    {
        // The drive-letter check relies on a subtraction wrapping for characters that sort before 'a'.
        // A consumer compiling with CheckForOverflowUnderflow must still get false rather than an
        // OverflowException, which is why the polyfill wraps that expression in unchecked. Compiling the
        // generated code with checkOverflow is the only way to observe this, since the checked context is
        // fixed at the consumer's compilation and not at the call site.
        var assemblies = await NuGetHelpers.GetNuGetReferences("NETStandard.Library", "2.0.3", "build/");

        var result = GenerateFiles(
            """
            public static class Test
            {
                public static bool NonLetterDrive() => System.IO.Path.IsPathFullyQualified(@"1:\dir");

                public static bool LetterDrive() => System.IO.Path.IsPathFullyQualified(@"C:\dir");
            }
            """,
            assemblyLocations: assemblies,
            includedPolyfills: "M:System.IO.Path.IsPathFullyQualified(System.String)",
            checkOverflow: true);

        var assembly = global::System.Reflection.Assembly.Load(result.Assembly!);
        var type = assembly.GetType("Test")!;

        if (OperatingSystem.IsWindows())
        {
            Assert.False((bool)type.GetMethod("NonLetterDrive")!.Invoke(null, null)!);
            Assert.True((bool)type.GetMethod("LetterDrive")!.Invoke(null, null)!);
        }
    }

    [Fact]
    public async Task PeriodicTimer_UsesMicrosoftBclTimeProviderTypes_WhenReferenced()
    {
        var assemblies = new List<string>();
        assemblies.AddRange(await NuGetHelpers.GetNuGetReferences("Microsoft.NETFramework.ReferenceAssemblies.net472", "1.0.3", ""));
        assemblies.AddRange(await NuGetHelpers.GetNuGetReferences("System.Threading.Tasks.Extensions", "4.5.4", "lib/net461/"));
        assemblies.AddRange(await NuGetHelpers.GetNuGetReferences("Microsoft.Bcl.AsyncInterfaces", "8.0.0", "lib/net462/"));
        assemblies.AddRange(await NuGetHelpers.GetNuGetReferences("Microsoft.Bcl.TimeProvider", "8.0.1", "lib/net462/"));

        var result = GenerateFiles(
            """
            using System;
            using System.Threading;

            class Test
            {
                void M()
                {
                    using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(1), TimeProvider.System);
                }
            }
            """,
            assemblyLocations: assemblies,
            includedPolyfills: "T:System.Threading.PeriodicTimer");

        var generatedFileNames = GetFileNames(result.GeneratorResult).ToArray();
        Assert.Contains("T_System.Threading.PeriodicTimer.g.cs", generatedFileNames, StringComparer.Ordinal);
        Assert.DoesNotContain("T_System.Threading.ITimer.g.cs", generatedFileNames, StringComparer.Ordinal);
        Assert.DoesNotContain("T_System.TimeProvider.g.cs", generatedFileNames, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Group_EnabledMembersAndSharedCodeAreEmittedInSingleFile()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETFramework.ReferenceAssemblies.net472", "1.0.3", "");
        var result = GenerateFiles(
            """
            using System.Globalization;

            class Test
            {
                void M()
                {
                    _ = int.TryParsePartial("12x", NumberStyles.Integer, null, out _, out _);
                    _ = double.TryParsePartial("1.5x", NumberStyles.Float, null, out _, out _);
                }
            }
            """,
            assemblyLocations: assemblies,
            includedPolyfills: "M:System.Int32.TryParsePartial(System.String;M:System.Double.TryParsePartial(System.String");

        var generatedFileNames = GetFileNames(result.GeneratorResult).ToArray();
        Assert.Equal(["Group_NumberPartialParsing.g.cs"], generatedFileNames);

        var content = GetGeneratedFileContent(result.GeneratorResult, "Group_NumberPartialParsing.g.cs");
        Assert.Equal(2, CountOccurrences(content, "public static bool TryParsePartial("));
        Assert.Equal(1, CountOccurrences(content, "file static class NumberPartialParser"));
        Assert.Equal(1, CountOccurrences(content, "using System.Globalization;"));
        Assert.DoesNotContain("using System.Text;", content, StringComparison.Ordinal);

        static int CountOccurrences(string text, string value)
        {
            var count = 0;
            var index = 0;
            while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += value.Length;
            }

            return count;
        }
    }

    [Fact]
    public async Task Group_NoMemberEnabled_FileIsNotEmitted()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETFramework.ReferenceAssemblies.net472", "1.0.3", "");
        var result = GenerateFiles("", assemblyLocations: assemblies, includedPolyfills: "T:System.Diagnostics.CodeAnalysis.StringSyntaxAttribute");
        Assert.DoesNotContain("Group_NumberPartialParsing.g.cs", GetFileNames(result.GeneratorResult), StringComparer.Ordinal);
    }

    [Fact]
    public async Task InternalsVisibleTo_EmbeddedTypesAreRegenerated()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("NETStandard.Library", "2.0.3", "build/");
        var tempGeneration = GenerateFiles("""[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("main")]""", assemblyName: "temp", assemblyLocations: assemblies);
        Assert.Single(GetFileNames(tempGeneration.GeneratorResult), file => file is "T_System.Diagnostics.CodeAnalysis.StringSyntaxAttribute.g.cs");
        Assert.Single(GetFileNames(tempGeneration.GeneratorResult), file => file is "M_System.IO.TextReader.ReadToEndAsync(System.Threading.CancellationToken).g.cs");
        Assert.Contains("[Microsoft.CodeAnalysis.EmbeddedAttribute]", GetGeneratedFileContent(tempGeneration.GeneratorResult, "T_System.Diagnostics.CodeAnalysis.StringSyntaxAttribute.g.cs"));

        var temp = Path.GetTempFileName() + ".dll";
        await File.WriteAllBytesAsync(temp, tempGeneration.Assembly!, TestContext.Current.CancellationToken);
        var result = GenerateFiles("", assemblyName: "main", assemblyLocations: assemblies.Append(temp));
        Assert.Single(GetFileNames(result.GeneratorResult), file => file is "T_System.Diagnostics.CodeAnalysis.StringSyntaxAttribute.g.cs");
        Assert.Single(GetFileNames(result.GeneratorResult), file => file is "M_System.IO.TextReader.ReadToEndAsync(System.Threading.CancellationToken).g.cs");
        Assert.Contains("[Microsoft.CodeAnalysis.EmbeddedAttribute]", GetGeneratedFileContent(result.GeneratorResult, "T_System.Diagnostics.CodeAnalysis.StringSyntaxAttribute.g.cs"));

    }

    [Fact]
    public async Task InternalsVisibleTo_TwoReferencedAssemblies_DoNotCauseAmbiguity()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("NETStandard.Library", "2.0.3", "build/");

        // Generate two assemblies that both expose internals to "main"
        var proj2Generation = GenerateFiles("""[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("main")]""", assemblyName: "proj2", assemblyLocations: assemblies);
        Assert.Single(GetFileNames(proj2Generation.GeneratorResult), file => file is "T_System.Diagnostics.CodeAnalysis.StringSyntaxAttribute.g.cs");

        var proj3Generation = GenerateFiles("""[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("main")]""", assemblyName: "proj3", assemblyLocations: assemblies);
        Assert.Single(GetFileNames(proj3Generation.GeneratorResult), file => file is "T_System.Diagnostics.CodeAnalysis.StringSyntaxAttribute.g.cs");

        var proj2Dll = Path.GetTempFileName() + ".dll";
        var proj3Dll = Path.GetTempFileName() + ".dll";
        await File.WriteAllBytesAsync(proj2Dll, proj2Generation.Assembly!, TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(proj3Dll, proj3Generation.Assembly!, TestContext.Current.CancellationToken);

        // "main" references both assemblies. The generator must still produce types
        // that would otherwise be ambiguous (CS0433) between proj2 and proj3.
        var result = GenerateFiles("", assemblyName: "main", assemblyLocations: assemblies.Append(proj2Dll).Append(proj3Dll));
        Assert.Single(GetFileNames(result.GeneratorResult), file => file is "T_System.Diagnostics.CodeAnalysis.StringSyntaxAttribute.g.cs");
        Assert.Contains("[Microsoft.CodeAnalysis.EmbeddedAttribute]", GetGeneratedFileContent(result.GeneratorResult, "T_System.Diagnostics.CodeAnalysis.StringSyntaxAttribute.g.cs"));
    }

    [Theory]
    [MemberData(nameof(GetConfigurations))]
    public async Task GeneratedCodeCompile(PackageReference[] packages, bool allowUnsafe)
    {
        var assemblies = new List<string>();
        foreach (var package in packages)
        {
            assemblies.AddRange(await NuGetHelpers.GetNuGetReferences(package.Name, package.Version, package.Path, package.Exclusions));
        }

        GenerateFiles("", assemblyLocations: [.. assemblies], allowUnsafe: allowUnsafe);
    }

    [Fact]
    public async Task GeneratedCodeCompile_WithWindowsFormsGlobalUsings()
    {
        // WinForms projects with ImplicitUsings bring both System.Threading and System.Windows.Forms in scope,
        // which makes unqualified type names such as Timer ambiguous (CS0104) in the generated code.
        var assemblies = new List<string>();
        assemblies.AddRange(await NuGetHelpers.GetNuGetReferences("Microsoft.NETFramework.ReferenceAssemblies.net481", "1.0.3", ""));
        assemblies.AddRange(await NuGetHelpers.GetNuGetReferences("System.Threading.Tasks.Extensions", "4.5.4", "lib/net461/"));
        assemblies.AddRange(await NuGetHelpers.GetNuGetReferences("Microsoft.Bcl.AsyncInterfaces", "8.0.0", "lib/net462/"));

        GenerateFiles(
            """
            global using System.Drawing;
            global using System.Windows.Forms;

            static class WinFormsUsage
            {
                public static object Form = typeof(Form);
                public static object Point = typeof(Point);
            }
            """,
            assemblyLocations: assemblies);
    }

    [Fact]
    public async Task GenericMathPolyfills_UseTypePresenceDefines()
    {
        var netCore31Assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/");
        var netCore31Result = GenerateFiles(
            "",
            assemblyLocations: netCore31Assemblies,
            includedPolyfills: "M:System.Linq.Enumerable.InfiniteSequence``1(``0,``0);M:System.Linq.Enumerable.Sequence``1(``0,``0,``0)");

        var infiniteSequence = GetGeneratedFileContent(netCore31Result.GeneratorResult, "M_System.Linq.Enumerable.InfiniteSequence``1(``0,``0).g.cs");
        var sequence = GetGeneratedFileContent(netCore31Result.GeneratorResult, "M_System.Linq.Enumerable.Sequence``1(``0,``0,``0).g.cs");
        Assert.DoesNotContain("#define MEZIANTOU_POLYFILL_TYPE_SYSTEM_NUMERICS_IADDITIONOPERATORS_3", infiniteSequence);
        Assert.DoesNotContain("#define MEZIANTOU_POLYFILL_TYPE_SYSTEM_NUMERICS_INUMBER_1", sequence);

        var net8Assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "8.0.0", "ref/net8.0/");
        var net8Result = GenerateFiles(
            "",
            assemblyLocations: net8Assemblies,
            includedPolyfills: "M:System.Linq.Enumerable.InfiniteSequence``1(``0,``0);M:System.Linq.Enumerable.Sequence``1(``0,``0,``0)");

        infiniteSequence = GetGeneratedFileContent(net8Result.GeneratorResult, "M_System.Linq.Enumerable.InfiniteSequence``1(``0,``0).g.cs");
        sequence = GetGeneratedFileContent(net8Result.GeneratorResult, "M_System.Linq.Enumerable.Sequence``1(``0,``0,``0).g.cs");
        Assert.Contains("#define MEZIANTOU_POLYFILL_TYPE_SYSTEM_NUMERICS_IADDITIONOPERATORS_3", infiniteSequence);
        Assert.Contains("#define MEZIANTOU_POLYFILL_TYPE_SYSTEM_NUMERICS_INUMBER_1", sequence);
    }

    [Fact]
    public async Task IsIncremental()
    {
        var assemblies = (await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/"))
            .Select(loc => MetadataReference.CreateFromFile(loc))
            .ToArray();

        var compilation = CSharpCompilation.Create("TestProject",
           new[] { CSharpSyntaxTree.ParseText("struct Test { }", cancellationToken: TestContext.Current.CancellationToken) },
           assemblies,
           new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var generator = new PolyfillGenerator();
        var sourceGenerator = generator.AsSourceGenerator();

        // trackIncrementalGeneratorSteps allows to report info about each step of the generator
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: new ISourceGenerator[] { sourceGenerator },
            optionsProvider: new TestAnalyzerConfigOptionsProvider(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["build_property.MeziantouPolyfill_IncludedPolyfills"] = "*",
                ["build_property.MeziantouPolyfill_ExcludedPolyfills"] = "test",
            }),
            driverOptions: new GeneratorDriverOptions(default, trackIncrementalGeneratorSteps: true));

        // Run the generator
        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);

        // Update the compilation and rerun the generator
        compilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("// dummy", cancellationToken: TestContext.Current.CancellationToken));
        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);

        // Assert the driver doesn't recompute the output
        var result = driver.GetRunResult().Results.Single();
        var allOutputs = result.TrackedOutputSteps.SelectMany(outputStep => outputStep.Value).SelectMany(output => output.Outputs);
        var output = Assert.Single(allOutputs);
        Assert.Equal(IncrementalStepRunReason.Cached, output.Reason);

        // Assert the driver use the cached result
        var assemblyNameOutputs = result.TrackedSteps["Members"].Single().Outputs;
        output = Assert.Single(assemblyNameOutputs);
        Assert.Equal(IncrementalStepRunReason.Unchanged, output.Reason);
    }

    [Theory]
    [MemberData(nameof(GetPolyfillGenerationLanguageVersions))]
    public async Task GeneratePolyfills_ForLanguageVersions(LanguageVersion languageVersion, bool supportsExtensionMembers)
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/");

        var result = GenerateFiles("", assemblyLocations: assemblies, languageVersion: languageVersion);
        var generatedFileNames = GetFileNames(result.GeneratorResult).ToArray();

        Assert.Contains(generatedFileNames, file => file.Contains("UnscopedRefAttribute", StringComparison.Ordinal));
        if (supportsExtensionMembers)
        {
            Assert.Contains(generatedFileNames, file => file.Contains("ThrowIfNullOrEmpty", StringComparison.Ordinal));
        }
        else
        {
            Assert.DoesNotContain(generatedFileNames, file => file.Contains("ThrowIfNullOrEmpty", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Nullable_GetValueRefOrDefaultRef_IsGenerated_ForOlderFrameworks()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "6.0.0", "ref/net6.0/");

        var result = GenerateFiles(
            """
            class Test
            {
                static int Read(ref readonly int? value)
                {
                    ref readonly int valueRef = ref System.Nullable.GetValueRefOrDefaultRef(in value);
                    return valueRef;
                }
            }
            """,
            assemblyLocations: assemblies,
            includedPolyfills: "M:System.Nullable.GetValueRefOrDefaultRef``1(System.Nullable{``0}@)",
            languageVersion: LanguageVersion.CSharp14);

        Assert.Contains(GetFileNames(result.GeneratorResult), file => file.Contains("GetValueRefOrDefaultRef", StringComparison.Ordinal));
    }

    public static TheoryData<PackageReference[], bool> GetMemoryMarshalWriteConfigurations()
    {
        return new TheoryData<PackageReference[], bool>
        {
            // MemoryMarshal.Write(Span<byte>, ref T) has the same documentation ID as Write(Span<byte>, in T),
            // so the polyfill is only skipped when the parameter ref kinds match.
            { new[] { new PackageReference("NETStandard.Library", "2.0.3", "build/"), new PackageReference("System.Memory", "4.5.5", "lib/netstandard2.0/") }, true },
            { new[] { new PackageReference("Microsoft.NETCore.App.Ref", "7.0.5", "ref/net7.0/") }, true },
            { new[] { new PackageReference("Microsoft.NETCore.App.Ref", "8.0.0", "ref/net8.0/") }, false },
        };
    }

    [Theory]
    [MemberData(nameof(GetMemoryMarshalWriteConfigurations))]
    public async Task MemoryMarshal_Write_In_IsGenerated_WhenOnlyRefOverloadExists(PackageReference[] packages, bool expectPolyfill)
    {
        var assemblies = new List<string>();
        foreach (var package in packages)
        {
            assemblies.AddRange(await NuGetHelpers.GetNuGetReferences(package.Name, package.Version, package.Path, package.Exclusions));
        }

        var result = GenerateFiles(
            """
            using System;
            using System.Runtime.InteropServices;

            class Test
            {
                static void M(Span<byte> destination, int value)
                {
                    MemoryMarshal.Write(destination, in value);
                    MemoryMarshal.Write(destination, value);
                }
            }
            """,
            assemblyLocations: assemblies,
            includedPolyfills: "M:System.Runtime.InteropServices.MemoryMarshal.Write``1(System.Span{System.Byte},``0@)",
            languageVersion: LanguageVersion.CSharp14);

        var generatedFileNames = GetFileNames(result.GeneratorResult).ToArray();
        if (expectPolyfill)
        {
            Assert.Contains(generatedFileNames, file => file.Contains("MemoryMarshal.Write", StringComparison.Ordinal));
        }
        else
        {
            Assert.DoesNotContain(generatedFileNames, file => file.Contains("MemoryMarshal.Write", StringComparison.Ordinal));
        }
    }

    public static TheoryData<LanguageVersion, bool> GetPolyfillGenerationLanguageVersions()
    {
        return new TheoryData<LanguageVersion, bool>
        {
            { LanguageVersion.CSharp13, false },
            { LanguageVersion.CSharp14, true },
            { LanguageVersion.Latest, true },
            { LanguageVersion.Preview, true },
        };
    }

    [Theory]
    [MemberData(nameof(GetRuntimeWithoutByRefLikeGenericSupportLanguageVersions))]
    public async Task SpanAction_AllowsRefStructConstraint_IsNotGenerated_WhenRuntimeDoesNotSupportByRefLikeGenerics(LanguageVersion languageVersion)
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("NETStandard.Library", "2.0.3", "build/");
        var result = GenerateFiles(
            """
            namespace System
            {
                public readonly ref struct Span<T>
                {
                }
            }
            """,
            assemblyLocations: assemblies,
            includedPolyfills: "T:System.Buffers.SpanAction`2",
            languageVersion: languageVersion);

        var content = GetGeneratedFileContent(result.GeneratorResult, "T_System.Buffers.SpanAction`2.g.cs");
        Assert.DoesNotContain("#define MEZIANTOU_POLYFILL_SUPPORT_ALLOWS_REF_STRUCT", content);
    }

    [Fact]
    public async Task AllowsRefStructDefine_IsGenerated_WhenLanguageAndRuntimeSupportByRefLikeGenerics()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "9.0.0", "ref/net9.0/");
        var result = GenerateFiles(
            "",
            assemblyLocations: assemblies,
            includedPolyfills: "P:System.Net.Http.HttpMethod.Query",
            languageVersion: LanguageVersion.CSharp14);

        var content = GetGeneratedFileContent(result.GeneratorResult, "P_System.Net.Http.HttpMethod.Query.g.cs");
        Assert.Contains("#define MEZIANTOU_POLYFILL_SUPPORT_ALLOWS_REF_STRUCT", content);
    }

    [Fact]
    public async Task UpdatedMemorySafetyRulesDefine_IsNotGenerated_WhenTheCompilerFeatureIsDisabled()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "9.0.0", "ref/net9.0/");
        var result = GenerateFiles(
            "",
            assemblyLocations: assemblies,
            includedPolyfills: "M:System.Console.OpenStandardInputHandle",
            updatedMemorySafetyRules: false);

        var content = GetGeneratedFileContent(result.GeneratorResult, "M_System.Console.OpenStandardInputHandle.g.cs");
        Assert.DoesNotContain("#define MEZIANTOU_POLYFILL_SUPPORT_UPDATED_MEMORY_SAFETY_RULES", content);
        Assert.Contains("private static extern IntPtr GetStdHandle", content);
    }

    [Fact]
    public async Task UpdatedMemorySafetyRulesDefine_IsGenerated_WhenTheCompilerFeatureIsEnabled()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "9.0.0", "ref/net9.0/");

        // 'mustCompile' asserts the generated 'extern' member carries the 'safe' modifier the rules require
        var result = GenerateFiles(
            "",
            assemblyLocations: assemblies,
            includedPolyfills: "M:System.Console.OpenStandardInputHandle",
            updatedMemorySafetyRules: true);

        var content = GetGeneratedFileContent(result.GeneratorResult, "M_System.Console.OpenStandardInputHandle.g.cs");
        Assert.Contains("#define MEZIANTOU_POLYFILL_SUPPORT_UPDATED_MEMORY_SAFETY_RULES", content);
        Assert.Contains("private static safe extern IntPtr GetStdHandle", content);
    }

    public static TheoryData<LanguageVersion> GetRuntimeWithoutByRefLikeGenericSupportLanguageVersions()
    {
        return new TheoryData<LanguageVersion>
        {
            LanguageVersion.CSharp12,
            LanguageVersion.CSharp13,
            LanguageVersion.Latest,
            LanguageVersion.Preview,
        };
    }

    [Fact]
    public async Task PolyfillExtensions_NotGenerated_WhenNoPolyfillsRequired()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", LatestDotnetPackageVersion, $"ref/{LatestDotnetTfm}/");
        var result = GenerateFiles("", assemblyLocations: assemblies);

        var allFileNames = result.GeneratorResult.GeneratedTrees.Select(tree => Path.GetFileName(tree.FilePath));
        Assert.DoesNotContain("PolyfillExtensions.g.cs", allFileNames, StringComparer.Ordinal);
    }

    [Fact]
    public async Task PolyfillExtensions_NotGenerated_WhenIncludeFilterMatchesNoPolyfill()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/");
        var result = GenerateFiles("", assemblyLocations: assemblies, includedPolyfills: "T:Some.Type.That.Does.Not.Exist");

        var allFileNames = result.GeneratorResult.GeneratedTrees.Select(tree => Path.GetFileName(tree.FilePath));
        Assert.DoesNotContain("PolyfillExtensions.g.cs", allFileNames, StringComparer.Ordinal);
    }

    [Fact]
    public async Task EmbeddedAttribute_NotGenerated_WhenNoPolyfillsRequired()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", LatestDotnetPackageVersion, $"ref/{LatestDotnetTfm}/");
        var result = GenerateFiles("", assemblyLocations: assemblies);

        var generatedFileNames = GetFileNames(result.GeneratorResult).ToArray();
        var allFileNames = result.GeneratorResult.GeneratedTrees.Select(tree => Path.GetFileName(tree.FilePath)).ToArray();
        Assert.Empty(generatedFileNames);
        Assert.DoesNotContain("Microsoft.CodeAnalysis.EmbeddedAttribute.cs", allFileNames, StringComparer.Ordinal);
    }

    [Fact]
    public async Task EmbeddedAttribute_NotGenerated_WhenIncludeFilterMatchesNoPolyfill()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/");
        var result = GenerateFiles("", assemblyLocations: assemblies, includedPolyfills: "T:Some.Type.That.Does.Not.Exist");

        var allFileNames = result.GeneratorResult.GeneratedTrees.Select(tree => Path.GetFileName(tree.FilePath));
        Assert.DoesNotContain("Microsoft.CodeAnalysis.EmbeddedAttribute.cs", allFileNames, StringComparer.Ordinal);
    }

    [Fact]
    public async Task EmbeddedAttribute_Generated_WhenAtLeastOnePolyfillRequired()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/");
        var result = GenerateFiles("", assemblyLocations: assemblies, includedPolyfills: "M:System.Linq.Enumerable.OrderDescending``1(System.Collections.Generic.IEnumerable{``0})");

        var allFileNames = result.GeneratorResult.GeneratedTrees.Select(tree => Path.GetFileName(tree.FilePath));
        Assert.Contains("Microsoft.CodeAnalysis.EmbeddedAttribute.cs", allFileNames, StringComparer.Ordinal);
    }

    [Fact]
    public async Task PolyfillExtensions_OnlyContainsHostsForEnabledPolyfills()
    {
        // OrderDescending is hosted by the bare PolyfillExtensions class. With this filter,
        // none of the per-type extension hosts (PolyfillExtensions_Byte, _MD5, ...) should appear.
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/");
        var result = GenerateFiles(
            "",
            assemblyLocations: assemblies,
            includedPolyfills: "M:System.Linq.Enumerable.OrderDescending``1(System.Collections.Generic.IEnumerable{``0})");

        var lines = GetGeneratedFileLines(result.GeneratorResult, "PolyfillExtensions.g.cs");

        Assert.Contains("internal static partial class PolyfillExtensions", lines, StringComparer.Ordinal);

        Assert.DoesNotContain("internal static partial class PolyfillExtensions_Byte", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_Decimal", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_Double", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_Int16", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_Int32", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_Int64", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_IntPtr", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_MD5", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_SByte", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_SHA256", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_Single", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_Task", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_UInt16", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_UInt32", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_UInt64", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_UIntPtr", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_XDocument", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions_XElement", lines, StringComparer.Ordinal);
    }

    [Fact]
    public async Task PolyfillExtensions_EmitsTypeSpecificHost_WithoutBareHost()
    {
        // MD5.HashData is hosted by PolyfillExtensions_MD5; no other polyfill is enabled,
        // so the bare PolyfillExtensions class declaration must be skipped.
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/");
        var result = GenerateFiles(
            "",
            assemblyLocations: assemblies,
            includedPolyfills: "M:System.Security.Cryptography.MD5.HashData(System.ReadOnlySpan{System.Byte})");

        var lines = GetGeneratedFileLines(result.GeneratorResult, "PolyfillExtensions.g.cs");

        Assert.Contains("internal static partial class PolyfillExtensions_MD5", lines, StringComparer.Ordinal);
        Assert.DoesNotContain("internal static partial class PolyfillExtensions", lines, StringComparer.Ordinal);
    }

    [Fact]
    public async Task PolyfillExtensions_NotGenerated_WhenLanguageDoesNotSupportExtensions()
    {
        // Every PolyfillExtensions* host carries `extension(...)` blocks that need C# 14+.
        // On older language versions, no host class is emitted, so the file must be skipped.
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/");
        var result = GenerateFiles(
            "",
            assemblyLocations: assemblies,
            includedPolyfills: "F:System.DateTimeOffset.UnixEpoch",
            languageVersion: LanguageVersion.CSharp13);

        var allFileNames = result.GeneratorResult.GeneratedTrees.Select(tree => Path.GetFileName(tree.FilePath));
        Assert.DoesNotContain("PolyfillExtensions.g.cs", allFileNames, StringComparer.Ordinal);
    }

    [Fact]
    public async Task DebugFile_NotGenerated_ByDefault()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/");

        var result = GenerateFiles(
            "",
            assemblyLocations: assemblies,
            includedPolyfills: "M:System.Linq.Enumerable.OrderDescending``1(System.Collections.Generic.IEnumerable{``0})");

        Assert.DoesNotContain("Debug.g.cs", GetFileNames(result.GeneratorResult, includeAlwaysGeneratedFiles: true), StringComparer.Ordinal);
    }

    [Fact]
    public async Task DebugFile_Generated_WhenEnabled()
    {
        var assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/");

        var result = GenerateFiles(
            "",
            assemblyLocations: assemblies,
            includedPolyfills: "M:System.Linq.Enumerable.OrderDescending``1(System.Collections.Generic.IEnumerable{``0})",
            generateDebugFile: true);

        var content = GetGeneratedFileContent(result.GeneratorResult, "Debug.g.cs");
        Assert.Contains("// GenerateDebugFile: True", content);
        Assert.Contains("// M:System.Linq.Enumerable.OrderDescending``1(System.Collections.Generic.IEnumerable{``0}): True", content);
    }

    [Fact]
    public async Task DebugFile_ReportsSkipReasons()
    {
        var netCore31Assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/");
        var latestAssemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETCore.App.Ref", LatestDotnetPackageVersion, $"ref/{LatestDotnetTfm}/");
        var net462Assemblies = await NuGetHelpers.GetNuGetReferences("Microsoft.NETFramework.ReferenceAssemblies.net462", "1.0.3", "");

        var excludedResult = GenerateFiles(
            "",
            assemblyLocations: netCore31Assemblies,
            includedPolyfills: "M:System.Linq.Enumerable.OrderDescending``1(System.Collections.Generic.IEnumerable{``0})",
            excludedPolyfills: "M:System.Linq.Enumerable.OrderDescending``1(System.Collections.Generic.IEnumerable{``0})",
            generateDebugFile: true);
        var excludedContent = GetGeneratedFileContent(excludedResult.GeneratorResult, "Debug.g.cs");
        Assert.Contains("// M:System.Linq.Enumerable.OrderDescending``1(System.Collections.Generic.IEnumerable{``0}): False (excluded by options)", excludedContent);

        var alreadyAvailableResult = GenerateFiles(
            "",
            assemblyLocations: latestAssemblies,
            includedPolyfills: "M:System.Linq.Enumerable.OrderDescending``1(System.Collections.Generic.IEnumerable{``0})",
            generateDebugFile: true);
        var alreadyAvailableContent = GetGeneratedFileContent(alreadyAvailableResult.GeneratorResult, "Debug.g.cs");
        Assert.Contains("// M:System.Linq.Enumerable.OrderDescending``1(System.Collections.Generic.IEnumerable{``0}): False (already available in compilation)", alreadyAvailableContent);

        var missingTypeResult = GenerateFiles(
            "",
            assemblyLocations: net462Assemblies,
            includedPolyfills: "M:System.Random.NextBytes(System.Span{System.Byte})",
            generateDebugFile: true);
        var missingTypeContent = GetGeneratedFileContent(missingTypeResult.GeneratorResult, "Debug.g.cs");
        Assert.Contains("// M:System.Random.NextBytes(System.Span{System.Byte}): False (missing required features: T:System.Span`1)", missingTypeContent);

        var conditionalResult = GenerateFiles(
            "",
            assemblyLocations: netCore31Assemblies,
            includedPolyfills: "T:System.ITupleInternal",
            generateDebugFile: true);
        var conditionalContent = GetGeneratedFileContent(conditionalResult.GeneratorResult, "Debug.g.cs");
        Assert.Contains("// T:System.ITupleInternal: False (conditional dependencies not generated: T:System.ValueTuple", conditionalContent);
    }

    private static string[] GetGeneratedFileLines(GeneratorDriverRunResult generatorResult, string fileName)
    {
        return GetGeneratedFileContent(generatorResult, fileName)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n');
    }

    public static TheoryData<PackageReference[], bool> GetConfigurations()
    {
        var packagesCombination = new List<PackageReference[]>
        {
            { new[] { new PackageReference("Microsoft.NETCore.App.Ref", LatestDotnetPackageVersion, $"ref/{LatestDotnetTfm}/") } },
            { new[] { new PackageReference("Microsoft.NETCore.App.Ref", "10.0.0", "ref/net10.0/") } },
            { new[] { new PackageReference("Microsoft.NETCore.App.Ref", "9.0.0", "ref/net9.0/") } },
            { new[] { new PackageReference("Microsoft.NETCore.App.Ref", "8.0.0", "ref/net8.0/") } },
            { new[] { new PackageReference("Microsoft.NETCore.App.Ref", "7.0.5", "ref/net7.0/") } },
            { new[] { new PackageReference("Microsoft.NETCore.App.Ref", "6.0.16", "ref/net6.0/") } },
            { new[] { new PackageReference("Microsoft.NETCore.App.Ref", "5.0.0", "ref/net5.0/") } },
            { new[] { new PackageReference("Microsoft.NETCore.App.Ref", "3.1.0", "ref/netcoreapp3.1/") } },
            { new[] { new PackageReference("Microsoft.NETFramework.ReferenceAssemblies.net481", "1.0.3", ""), new PackageReference("system.collections.immutable", "1.5.0", "lib/netstandard2.0/"), new PackageReference("System.Memory", "4.5.5", "lib/net461/") } },
            { new[] { new PackageReference("Microsoft.NETFramework.ReferenceAssemblies.net481", "1.0.3", "") } },
            { new[] { new PackageReference("Microsoft.NETFramework.ReferenceAssemblies.net48", "1.0.3", "") } },
            { new[] { new PackageReference("Microsoft.NETFramework.ReferenceAssemblies.net472", "1.0.3", "") } },
            { new[] { new PackageReference("Microsoft.NETFramework.ReferenceAssemblies.net471", "1.0.3", "") } },
            { new[] { new PackageReference("Microsoft.NETFramework.ReferenceAssemblies.net47", "1.0.3", "") } },
            { new[] { new PackageReference("Microsoft.NETFramework.ReferenceAssemblies.net462", "1.0.3", "") { Exclusions = ["build/.NETFramework/v4.6.2/System.Net.Http.dll"] } } },
            { new[] { new PackageReference("Microsoft.NETFramework.ReferenceAssemblies.net462", "1.0.3", ""), new PackageReference("Microsoft.Bcl.Memory", "10.0.8", "lib/net462/") } },
            { new[] { new PackageReference("Microsoft.NETFramework.ReferenceAssemblies.net462", "1.0.3", "") } },
            { new[] { new PackageReference("Microsoft.NETFramework.ReferenceAssemblies.net461", "1.0.3", "") } },
            { new[] { new PackageReference("Microsoft.NETFramework.ReferenceAssemblies.net461", "1.0.3", ""), new PackageReference("System.Memory", "4.5.5", "lib/net461/") } },
            { new[] { new PackageReference("Microsoft.NETFramework.ReferenceAssemblies.net461", "1.0.3", ""), new PackageReference("System.ValueTuple", "4.5.0", "lib/net461/") } },
            { new[] { new PackageReference("Microsoft.NETFramework.ReferenceAssemblies.net461", "1.0.3", ""), new PackageReference("System.Memory", "4.5.5", "lib/net461/"), new PackageReference("System.ValueTuple", "4.5.0", "lib/net461/") } },
            { new[] { new PackageReference("Microsoft.NETFramework.ReferenceAssemblies.net46", "1.0.3", "") } },
            { new[] { new PackageReference("NETStandard.Library", "2.0.3", "") } },
            { new[] { new PackageReference("NETStandard.Library", "2.0.3", ""), new PackageReference("System.ValueTuple", "4.5.0", "lib/netstandard2.0/") } },
            { new[] { new PackageReference("NETStandard.Library", "2.0.3", ""), new PackageReference("System.Memory", "4.5.5", "lib/netstandard2.0/") } },
            { new[] { new PackageReference("NETStandard.Library", "2.0.3", ""), new PackageReference("System.ValueTuple", "4.5.0", "lib/netstandard2.0/"), new PackageReference("System.Memory", "4.5.5", "lib/netstandard2.0/") } },
        };

        var result = new TheoryData<PackageReference[], bool>();
        foreach (var allowUnsafe in new[] { true, false })
        {
            foreach (var packages in packagesCombination)
            {
                result.Add(packages, allowUnsafe);
            }
        }

        return result;
    }

    private static IEnumerable<string> GetFileNames(GeneratorDriverRunResult generatorResult, bool includeAlwaysGeneratedFiles = false)
    {
        var fileNames = generatorResult.GeneratedTrees.Select(tree => Path.GetFileName(tree.FilePath));
        if (!includeAlwaysGeneratedFiles)
        {
            fileNames = fileNames.Where(name => name != "Debug.g.cs" && name != "PolyfillExtensions.g.cs" && name != "Microsoft.CodeAnalysis.EmbeddedAttribute.cs");
        }

        return fileNames.Order(StringComparer.Ordinal);
    }

    private static string GetGeneratedFileContent(GeneratorDriverRunResult generatorResult, string fileName)
    {
        var tree = Assert.Single(generatorResult.GeneratedTrees.Where(tree => Path.GetFileName(tree.FilePath) == fileName));
        return tree.GetText().ToString();
    }

    private static string FormatDiagnosticsWithSource(IEnumerable<Diagnostic> diagnostics)
    {
        if (!diagnostics.Any())
            return "";

        var sb = new StringBuilder();
        sb.AppendLine("Diagnostics:");

        foreach (var diagnostic in diagnostics)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"  {diagnostic}");

            if (diagnostic.Location.IsInSource && diagnostic.Location.SourceTree != null)
            {
                var tree = diagnostic.Location.SourceTree;
                var lineSpan = diagnostic.Location.GetLineSpan();
                var sourceText = tree.GetText();

                // Get the line with the error
                var startLine = lineSpan.StartLinePosition.Line;
                var endLine = lineSpan.EndLinePosition.Line;

                // Show a few lines of context
                var contextStart = Math.Max(0, startLine - 2);
                var contextEnd = Math.Min(sourceText.Lines.Count - 1, endLine + 2);

                sb.AppendLine($"    File: {Path.GetFileName(tree.FilePath)}");
                sb.AppendLine("    Source:");

                for (var i = contextStart; i <= contextEnd; i++)
                {
                    var line = sourceText.Lines[i];
                    var lineNumber = i + 1;
                    var prefix = (i >= startLine && i <= endLine) ? ">>> " : "    ";
                    sb.AppendLine(CultureInfo.InvariantCulture, $"{prefix}{lineNumber,4}: {line}");
                }

                sb.AppendLine();
            }
        }

        return sb.ToString();
    }

    [SuppressMessage("Design", "CA1034:Nested types should not be visible")]
    public sealed class PackageReference : IXunitSerializable
    {
        public string Name { get; set; }
        public string Version { get; set; }
        public string Path { get; set; }

        [SuppressMessage("Performance", "CA1819:Properties should not return arrays")]
        public string[]? Exclusions { get; set; }

        public PackageReference()
            : this("", "", "")
        {
        }

        public PackageReference(string name, string version, string path)
        {
            Name = name;
            Version = version;
            Path = path;
        }

        public void Deserialize(IXunitSerializationInfo info)
        {
            Name = info.GetValue<string>("Name") ?? throw new InvalidOperationException("Missing Name");
            Version = info.GetValue<string>("Version") ?? throw new InvalidOperationException("Missing Version");
            Path = info.GetValue<string>("Path") ?? throw new InvalidOperationException("Missing Path");
            Exclusions = info.GetValue<string[]>("Exclusions");
        }

        public void Serialize(IXunitSerializationInfo info)
        {
            info.AddValue("Name", Name);
            info.AddValue("Version", Version);
            info.AddValue("Path", Path);
            info.AddValue("Exclusions", Exclusions);
        }
    }

    private static (GeneratorDriverRunResult GeneratorResult, Compilation OutputCompilation, byte[]? Assembly) GenerateFiles(string file, string assemblyName = "compilation", bool mustCompile = true, IEnumerable<string>? assemblyLocations = null, string? includedPolyfills = null, string? excludedPolyfills = null, bool generateDebugFile = false, LanguageVersion languageVersion = LanguageVersion.Preview, bool allowUnsafe = true, bool checkOverflow = false, bool updatedMemorySafetyRules = false, string? minimumTargetFramework = null)
    {
        assemblyLocations ??= Array.Empty<string>();
        var references = assemblyLocations
            .Select(loc => MetadataReference.CreateFromFile(loc))
            .ToArray();

        var options = new CSharpParseOptions(languageVersion: languageVersion);
        if (updatedMemorySafetyRules)
        {
            options = options.WithFeatures([new KeyValuePair<string, string>("updated-memory-safety-rules", "true")]);
        }

        var compilation = CSharpCompilation.Create(assemblyName,
            new[] { CSharpSyntaxTree.ParseText(file, options) },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: allowUnsafe, checkOverflow: checkOverflow));

        var generator = new PolyfillGenerator().AsSourceGenerator();

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: new ISourceGenerator[] { generator },
            parseOptions: options,
            optionsProvider: new TestAnalyzerConfigOptionsProvider(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["build_property.MeziantouPolyfill_IncludedPolyfills"] = includedPolyfills,
                ["build_property.MeziantouPolyfill_ExcludedPolyfills"] = excludedPolyfills,
                ["build_property.MeziantouPolyfill_GenerateDebugFile"] = generateDebugFile ? "true" : null,
                ["build_property.MeziantouPolyfill_MinimumTargetFramework"] = minimumTargetFramework,
            }));

        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var diagnostics);
        Assert.False(diagnostics.Any(), FormatDiagnosticsWithSource(diagnostics));

        var runResult = driver.GetRunResult();

        // Validate the output project compiles
        using var ms = new MemoryStream();
        var result = outputCompilation.Emit(ms);
        if (mustCompile)
        {
            var tree = runResult.GeneratedTrees.FirstOrDefault(tree => tree.FilePath == "Meziantou.Polyfill\\Meziantou.Polyfill.PolyfillGenerator\\Debug.g.cs");
            var diags = string.Join("\n", result.Diagnostics);
            Assert.True(result.Success, "Compilation error:\n" + diags + "\n" + tree);
            Assert.False(result.Diagnostics.Any(), FormatDiagnosticsWithSource(result.Diagnostics));
        }

        return (runResult, outputCompilation, result.Success ? ms.ToArray() : null);
    }

    private sealed class TestAnalyzerConfigOptionsProvider : AnalyzerConfigOptionsProvider
    {
        private readonly Dictionary<string, string?> _values;

        public TestAnalyzerConfigOptionsProvider(Dictionary<string, string?> values)
        {
            _values = values ?? [];
        }

        public override AnalyzerConfigOptions GlobalOptions => new TestAnalyzerConfigOptions(_values);
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new TestAnalyzerConfigOptions(_values);
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new TestAnalyzerConfigOptions(_values);

        private sealed class TestAnalyzerConfigOptions : AnalyzerConfigOptions
        {
            private readonly Dictionary<string, string?> _values;

            public TestAnalyzerConfigOptions(Dictionary<string, string?> values)
            {
                _values = values;
            }

            public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value)
            {
                return _values.TryGetValue(key, out value);
            }
        }
    }

    private static class NuGetHelpers
    {
        private static readonly ConcurrentDictionary<string, Lazy<Task<string[]>>> Cache = new(StringComparer.Ordinal);

        public static async Task<string[]> GetNuGetReferences(string packageName, string version, string path, string[]? exclusions = null)
        {
            var bytes = Encoding.UTF8.GetBytes("v2:" + packageName + '@' + version + ':' + path + ':' + string.Join(',', exclusions ?? []));
            var hash = SHA256.HashData(bytes);
            var key = Convert.ToBase64String(hash).Replace('/', '_');
            var task = Cache.GetOrAdd(key, _ => new Lazy<Task<string[]>>(Download));
            try
            {
                return await task.Value.ConfigureAwait(false);
            }
            catch
            {
                _ = Cache.TryRemove(key, out _);
                throw;
            }

            async Task<string[]> Download()
            {
                var cacheFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Meziantou.AnalyzerTests", "ref", key);
                var completionFile = Path.Combine(cacheFolder, ".complete");
                bool IsCacheValid()
                {
                    if (!Directory.Exists(cacheFolder))
                        return false;

                    if (File.Exists(completionFile))
                        return true;

                    return Directory.EnumerateFileSystemEntries(cacheFolder).Any();
                }

                if (!IsCacheValid())
                {
                    var tempFolder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
                    try
                    {
                        Directory.CreateDirectory(tempFolder);
                        await using var stream = await SharedHttpClient.InstanceWithAutoRedirect.GetStreamAsync(new Uri($"https://www.nuget.org/api/v2/package/{packageName}/{version}")).ConfigureAwait(false);
                        await using var zip = new ZipArchive(stream, ZipArchiveMode.Read);

                        foreach (var entry in zip.Entries)
                        {
                            if (string.IsNullOrEmpty(entry.Name))
                                continue;

                            var destinationPath = Path.Combine(tempFolder, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
                            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
                            await entry.ExtractToFileAsync(destinationPath, overwrite: true);
                        }

                        await File.WriteAllTextAsync(Path.Combine(tempFolder, ".complete"), string.Empty).ConfigureAwait(false);

                        try
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(cacheFolder)!);
                            Directory.Move(tempFolder, cacheFolder);
                        }
                        catch (Exception ex)
                        {
                            if (!IsCacheValid())
                            {
                                throw new InvalidOperationException("Cannot download NuGet package " + packageName + "@" + version, ex);
                            }
                        }
                    }
                    finally
                    {
                        if (Directory.Exists(tempFolder))
                        {
                            Directory.Delete(tempFolder, recursive: true);
                        }
                    }
                }

                var dlls = Directory.GetFiles(cacheFolder, "*.dll", SearchOption.AllDirectories);

                // Filter invalid .NET assembly
                var result = new List<string>();
                foreach (var dll in dlls)
                {
                    if (Path.GetFileName(dll) == "System.EnterpriseServices.Wrapper.dll")
                        continue;

                    if (Path.GetFileName(dll).EndsWith(".resources.dll", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var relativePath = Path.GetRelativePath(cacheFolder, dll).Replace('\\', '/');
                    if (!relativePath.StartsWith(path, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (exclusions != null)
                    {
                        if (exclusions.Any(exclusion => relativePath.StartsWith(exclusion, StringComparison.OrdinalIgnoreCase)))
                            continue;
                    }

                    try
                    {
                        using var stream = File.OpenRead(dll);
                        using var peFile = new PEReader(stream);
                        var metadataReader = peFile.GetMetadataReader();
                        result.Add(dll);
                    }
                    catch
                    {
                    }
                }

                return [.. result];
            }
        }
    }
}
