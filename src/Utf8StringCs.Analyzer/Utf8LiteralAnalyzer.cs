using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Utf8StringCs.Analyzer;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class Utf8LiteralAnalyzer : DiagnosticAnalyzer
{
    private const string Category = "Utf8StringCs.Usage";
    private const string PerformanceCategory = "Utf8StringCs.Performance";

    public static readonly DiagnosticDescriptor MethodReference = new(
        id: "UTF8S001",
        title: "Method cannot be referenced",
        messageFormat: "'{0}' cannot be used as a method group",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InvalidPackedLiteral = new(
        id: "UTF8S002",
        title: "Argument must be a valid packed UTF-8 literal",
        messageFormat: "The argument of '{0}' must be a constant string in the packed UTF-8 literal format",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InternalMethodCall = new(
        id: "UTF8S003",
        title: "Method is for generated code only",
        messageFormat: "'{0}' can only be called from the generated code",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UseUtf8Literal = new(
        id: "UTF8S004",
        title: "Use a u8 literal instead of a string literal",
        messageFormat: "Use a u8 literal (\"\"u8) instead of a string literal to create a Utf8String without conversion and allocation",
        category: PerformanceCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(MethodReference, InvalidPackedLiteral, InternalMethodCall, UseUtf8Literal);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var utf8String = compilationContext.Compilation.GetTypeByMetadataName(Utf8LiteralSyntax.Utf8StringMetadataName);
            var utf8StringExtensions = compilationContext.Compilation.GetTypeByMetadataName(Utf8LiteralSyntax.Utf8StringExtensionsMetadataName);
            compilationContext.RegisterOperationAction(ctx => AnalyzeInvocation(ctx, utf8String, utf8StringExtensions), OperationKind.Invocation);
            compilationContext.RegisterOperationAction(ctx => AnalyzeMethodReference(ctx, utf8String), OperationKind.MethodReference);
        });
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, INamedTypeSymbol? utf8String, INamedTypeSymbol? utf8StringExtensions)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (Utf8LiteralSyntax.IsToUtf8StringFromChars(method, utf8StringExtensions))
        {
            if (context.IsGeneratedCode == false
                && Utf8LiteralSyntax.GetArgument(invocation, 0)?.Value is IConversionOperation { Operand: var operand }
                && Utf8LiteralSyntax.IsStringLiteralOperation(operand)
                && operand.ConstantValue is { HasValue: true, Value: string value }
                && Utf8LiteralSyntax.IsWellFormedUtf16(value))
            {
                Report(context, UseUtf8Literal, operand.Syntax);
            }
        }
        else if (IsFromPackedLiteral(method, utf8String))
        {
            if (Utf8LiteralSyntax.IsInInterceptorsClass(context.ContainingSymbol) == false)
            {
                Report(context, InternalMethodCall, invocation.Syntax, method.Name);
            }
            var packed = Utf8LiteralSyntax.GetArgument(invocation, 0);
            if (packed is null || packed.Value.ConstantValue is not { HasValue: true, Value: string value } || PackedLiteralFormat.IsValid(value) == false)
            {
                Report(context, InvalidPackedLiteral, packed?.Value.Syntax ?? invocation.Syntax, method.Name);
            }
        }
        else if (Utf8LiteralSyntax.IsInterceptor(method))
        {
            if (Utf8LiteralSyntax.IsInInterceptorsClass(context.ContainingSymbol) == false)
            {
                Report(context, InternalMethodCall, invocation.Syntax, method.Name);
            }
        }
    }

    private static void AnalyzeMethodReference(OperationAnalysisContext context, INamedTypeSymbol? utf8String)
    {
        var reference = (IMethodReferenceOperation)context.Operation;
        var method = reference.Method;
        if (IsFromPackedLiteral(method, utf8String) || Utf8LiteralSyntax.IsInterceptor(method))
        {
            Report(context, MethodReference, reference.Syntax, method.Name);
        }
    }

    private static bool IsFromPackedLiteral(IMethodSymbol method, INamedTypeSymbol? utf8String)
    {
        return utf8String is not null
            && method.Name == Utf8LiteralSyntax.FromPackedLiteralMethodName
            && SymbolEqualityComparer.Default.Equals(method.ContainingType, utf8String);
    }

    private static void Report(OperationAnalysisContext context, DiagnosticDescriptor descriptor, SyntaxNode node, params object[] args)
    {
        context.ReportDiagnostic(Diagnostic.Create(descriptor, node.GetLocation(), args));
    }
}
