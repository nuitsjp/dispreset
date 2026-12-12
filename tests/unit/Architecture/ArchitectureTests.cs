using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Shouldly;
using DisPreset.Analyzers;
using Xunit;

namespace DisPreset.UnitTests.Architecture;

public sealed class ArchitectureTests
{
    private const string AssemblyName = "DisPreset";

    [Theory]
    [InlineData("View", "ViewModel")]
    [InlineData("ViewModel", "Domain")]
    [InlineData("Infrastructure", "Domain")]
    [InlineData("View", "View")]
    [InlineData("ViewModel", "ViewModel")]
    [InlineData("Domain", "Domain")]
    [InlineData("Infrastructure", "Infrastructure")]
    [InlineData("", "View")]
    [InlineData("Compatibility", "Domain")]
    [InlineData("Domain", "Compatibility")]
    [InlineData("ViewModels", "Infrastructure")]
    [InlineData("Views", "Infrastructure")]
    public async Task FourLayerAllowedAndOutsideDependenciesHaveNoDiagnostics(string source, string target)
    {
        var diagnostics = await AnalyzeAsync(DependencySource(source, target));

        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("View", "Domain")]
    [InlineData("View", "Infrastructure")]
    [InlineData("ViewModel", "View")]
    [InlineData("ViewModel", "Infrastructure")]
    [InlineData("Domain", "View")]
    [InlineData("Domain", "ViewModel")]
    [InlineData("Domain", "Infrastructure")]
    [InlineData("Infrastructure", "View")]
    [InlineData("Infrastructure", "ViewModel")]
    public async Task OtherDependenciesAreErrors(string source, string target)
    {
        var diagnostics = await AnalyzeAsync(DependencySource(source, target));

        diagnostics.ShouldNotBeEmpty();
        diagnostics.ShouldAllBe(diagnostic => diagnostic.Id == "ARCH001" && diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public async Task UnusedUsingDoesNotCreateADependency()
    {
        var diagnostics = await AnalyzeAsync("""
            using DisPreset.Infrastructure;
            namespace DisPreset.Infrastructure { public class Target {} }
            namespace DisPreset.Domain { public class Source {} }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("using TargetAlias = DisPreset.Infrastructure.Target;", "public TargetAlias Value;")]
    [InlineData("", "public global::DisPreset.Infrastructure.Target Value;")]
    [InlineData("using static DisPreset.Infrastructure.Target;", "public int Value = Number;")]
    [InlineData("", "public int Value = DisPreset.Infrastructure.Target.Number;")]
    [InlineData("", "public object Value = DisPreset.Infrastructure.Target.Create();")]
    [InlineData("", "public System.Collections.Generic.List<DisPreset.Infrastructure.Target> Value;")]
    [InlineData("", "public DisPreset.Infrastructure.Target[] Value;")]
    [InlineData("", "public void Use<T>() where T : DisPreset.Infrastructure.Target {}")]
    public async Task AliasesMembersAndNestedTypesCannotHideADependency(string imports, string member)
    {
        var diagnostics = await AnalyzeAsync($$"""
            {{imports}}
            namespace DisPreset.Infrastructure
            {
                public class Target
                {
                    public const int Number = 1;
                    public static Target Create() => new Target();
                }
            }
            namespace DisPreset.Domain { public class Source { {{member}} } }
            """);

        diagnostics.ShouldNotBeEmpty();
        diagnostics.ShouldAllBe(diagnostic => diagnostic.Id == "ARCH001");
    }

    [Theory]
    [InlineData("public class Source : DisPreset.Infrastructure.Target {}")]
    [InlineData("[DisPreset.Infrastructure.Marker] public class Source {}")]
    [InlineData("public class Source { public int Value = (int)DisPreset.Infrastructure.Kind.First; }")]
    [InlineData("[System.CodeDom.Compiler.GeneratedCode(\"fixture\", \"1\")] public class Source { public DisPreset.Infrastructure.Target Value; }")]
    public async Task BasesAttributesEnumConstantsAndGeneratedCodeAreChecked(string declaration)
    {
        var diagnostics = await AnalyzeAsync($$"""
            namespace DisPreset.Infrastructure
            {
                public class Target {}
                public class MarkerAttribute : System.Attribute {}
                public enum Kind { First }
            }
            namespace DisPreset.Domain { {{declaration}} }
            """);

        diagnostics.ShouldNotBeEmpty();
        diagnostics.ShouldAllBe(diagnostic => diagnostic.Id == "ARCH001");
    }

    [Theory]
    [InlineData("new DisPreset.ViewModel.Target().Set(null)")]
    [InlineData("new DisPreset.ViewModel.Target(null)")]
    [InlineData("new DisPreset.ViewModel.Target().Set(new object())")]
    public async Task MethodAndConstructorSignaturesIncludeImplicitArgumentTypes(string expression)
    {
        var diagnostics = await AnalyzeAsync($$"""
            namespace DisPreset.Domain
            {
                public class Value {}
            }
            namespace DisPreset.ViewModel
            {
                public class Target
                {
                    public Target() {}
                    public Target(DisPreset.Domain.Value value) {}
                    public void Set(DisPreset.Domain.Value value) {}
                    public void Set(object value, DisPreset.Domain.Value other = null) {}
                }
            }
            namespace DisPreset.View { public class Source { public void Use() { {{expression}}; } } }
            """);

        diagnostics.ShouldNotBeEmpty();
        diagnostics.ShouldAllBe(diagnostic => diagnostic.Id == "ARCH001");
    }

    [Fact]
    public async Task ConvertedArgumentTypesAreCheckedAtTheArgument()
    {
        var diagnostics = await AnalyzeAsync("""
            namespace DisPreset.Domain { public class Value {} }
            namespace DisPreset.ViewModel
            {
                public class Target
                {
                    public static implicit operator DisPreset.Domain.Value(Target value) => new DisPreset.Domain.Value();
                }
            }
            namespace DisPreset
            {
                public static class Factory { public static void Set(DisPreset.Domain.Value value) {} }
            }
            namespace DisPreset.View
            {
                public class Source
                {
                    public void Use()
                    {
                        var value = new DisPreset.ViewModel.Target();
                        DisPreset.Factory.Set(value);
                    }
                }
            }
            """);

        diagnostics.ShouldContain(diagnostic => diagnostic.Id == "ARCH001" &&
            diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan) == "value");
    }

    [Fact]
    public async Task ProductAssemblyNameDeterminesTheNamespaceRoot()
    {
        var diagnostics = await AnalyzeAsync(DependencySource("Domain", "Infrastructure", "Acme.Notes"), "Acme.Notes");

        diagnostics.ShouldNotBeEmpty();
        diagnostics.ShouldAllBe(diagnostic => diagnostic.Id == "ARCH001");
    }

    [Fact]
    public async Task ExternalAssemblyTypesAreNotSubjectToLayerRules()
    {
        var external = CreateCompilation("namespace DisPreset.Infrastructure { public class Target {} }", "External.Library");
        using var image = new MemoryStream();
        external.Emit(image, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
        var reference = MetadataReference.CreateFromImage(image.ToArray());
        var diagnostics = await AnalyzeAsync(
            "namespace DisPreset.Domain { public class Source { public DisPreset.Infrastructure.Target Value; } }",
            additionalReference: reference);

        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Model")]
    [InlineData("Model.Domain.Notes")]
    [InlineData("Model.Infrastructure.Sqlite")]
    public async Task LegacyModelTypeDeclarationsAreRejected(string namespaceSuffix)
    {
        var diagnostics = await AnalyzeAsync($"namespace {AssemblyName}.{namespaceSuffix} {{ public class Legacy {{}} }}");

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe("ARCH002");
        diagnostics[0].Severity.ShouldBe(DiagnosticSeverity.Error);
    }

    private static string DependencySource(string source, string target, string root = AssemblyName)
    {
        var sourceNamespace = source.Length == 0 ? root : root + "." + source;
        return $$"""
            namespace {{root}}.{{target}} { public class Target {} }
            namespace {{sourceNamespace}} { public class Source { public {{root}}.{{target}}.Target Value; } }
            """;
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string source, string assemblyName = AssemblyName,
        MetadataReference? additionalReference = null)
    {
        var compilation = CreateCompilation(source, assemblyName, additionalReference);
        compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        return await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new LayerDependencyAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
    }

    private static CSharpCompilation CreateCompilation(string source, string assemblyName,
        MetadataReference? additionalReference = null)
    {
        var references = new[] { typeof(object).Assembly, typeof(List<>).Assembly, typeof(GeneratedCodeAttribute).Assembly }
            .Distinct().Select(assembly => MetadataReference.CreateFromFile(assembly.Location)).Cast<MetadataReference>().ToList();
        if (additionalReference is not null)
        {
            references.Add(additionalReference);
        }

        return CSharpCompilation.Create(assemblyName,
            new[] { CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }
}
