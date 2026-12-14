using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Utf8StringCs.Analyzer;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class Utf8LiteralAnalyzer : DiagnosticAnalyzer
{
    private const string Category = "Utf8StringCs.Safety";

    public static readonly DiagnosticDescriptor NotUtf8Literal = new(
        id: "UTF8S001",
        title: "Argument must be a u8 literal",
        messageFormat: "'{0}' can only be used with a u8 literal",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor MethodReference = new(
        id: "UTF8S002",
        title: "Method cannot be referenced",
        messageFormat: "'{0}' cannot be used as a method group",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor RuneLengthMismatch = new(
        id: "UTF8S003",
        title: "Rune length must match the u8 literal",
        messageFormat: "The rune length argument of '{0}' must be the constant {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InvalidAnchor = new(
        id: "UTF8S004",
        title: "Anchor must be a type of the current assembly",
        messageFormat: "The anchor argument of '{0}' must be a typeof expression of a type defined in the current assembly",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(NotUtf8Literal, MethodReference, RuneLengthMismatch, InvalidAnchor);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var utf8String = compilationContext.Compilation.GetTypeByMetadataName(Utf8LiteralSyntax.Utf8StringMetadataName);
            var assembly = compilationContext.Compilation.Assembly;
            compilationContext.RegisterOperationAction(ctx => AnalyzeInvocation(ctx, utf8String, assembly), OperationKind.Invocation);
            compilationContext.RegisterOperationAction(ctx => AnalyzeMethodReference(ctx, utf8String), OperationKind.MethodReference);
        });
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, INamedTypeSymbol? utf8String, IAssemblySymbol assembly)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (IsAsUtf8Literal(method))
        {
            var literal = GetArgument(invocation, 0);
            if (literal is null || TryGetUtf8Literal(literal.Value, out _) == false)
            {
                Report(context, NotUtf8Literal, literal?.Value.Syntax ?? invocation.Syntax, method.Name);
            }
        }
        else if (IsFromLiteralUnchecked(method, utf8String))
        {
            AnalyzeFromLiteralUnchecked(context, invocation, assembly);
        }
    }

    private static void AnalyzeFromLiteralUnchecked(OperationAnalysisContext context, IInvocationOperation invocation, IAssemblySymbol assembly)
    {
        var methodName = invocation.TargetMethod.Name;

        var literal = GetArgument(invocation, 0);
        if (literal is null || TryGetUtf8Literal(literal.Value, out var value) == false)
        {
            Report(context, NotUtf8Literal, literal?.Value.Syntax ?? invocation.Syntax, methodName);
        }
        else
        {
            var expected = Utf8LiteralSyntax.CountRunes(value);
            var runeLength = GetArgument(invocation, 1);
            if (runeLength is null || runeLength.Value.ConstantValue is not { HasValue: true, Value: int actual } || actual != expected)
            {
                Report(context, RuneLengthMismatch, runeLength?.Value.Syntax ?? invocation.Syntax, methodName, expected);
            }
        }

        var anchor = GetArgument(invocation, 2);
        if (anchor is null || IsValidAnchor(anchor.Value, assembly) == false)
        {
            Report(context, InvalidAnchor, anchor?.Value.Syntax ?? invocation.Syntax, methodName);
        }
    }

    private static void AnalyzeMethodReference(OperationAnalysisContext context, INamedTypeSymbol? utf8String)
    {
        var reference = (IMethodReferenceOperation)context.Operation;
        var method = reference.Method;
        if (IsAsUtf8Literal(method) || IsFromLiteralUnchecked(method, utf8String))
        {
            Report(context, MethodReference, reference.Syntax, method.Name);
        }
    }

    private static bool IsAsUtf8Literal(IMethodSymbol method)
    {
        var original = method.ReducedFrom ?? method;
        var type = original.ContainingType;
        return original.Name == Utf8LiteralSyntax.AsUtf8LiteralMethodName
            && type is not null
            && type.Name == Utf8LiteralSyntax.LiteralClassName
            && type.ContainingType is null
            && type.ContainingNamespace is { ContainingNamespace.IsGlobalNamespace: true, Name: Utf8LiteralSyntax.Namespace };
    }

    private static bool IsFromLiteralUnchecked(IMethodSymbol method, INamedTypeSymbol? utf8String)
    {
        return utf8String is not null
            && method.Name == Utf8LiteralSyntax.FromLiteralUncheckedMethodName
            && SymbolEqualityComparer.Default.Equals(method.ContainingType, utf8String);
    }

    private static IArgumentOperation? GetArgument(IInvocationOperation invocation, int ordinal)
    {
        foreach (var argument in invocation.Arguments)
        {
            if (argument.Parameter?.Ordinal == ordinal)
            {
                return argument;
            }
        }
        return null;
    }

    private static bool TryGetUtf8Literal(IOperation operation, out string value)
    {
        if (IsUtf8LiteralOperation(operation) == false)
        {
            value = "";
            return false;
        }
        return Utf8LiteralSyntax.TryGetValue(operation.Syntax, out value);
    }

    private static bool IsUtf8LiteralOperation(IOperation operation)
    {
        return operation switch
        {
            IUtf8StringOperation => true,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, OperatorMethod: null } binary =>
                IsUtf8LiteralOperation(binary.LeftOperand) && IsUtf8LiteralOperation(binary.RightOperand),
            _ => false,
        };
    }

    private static bool IsValidAnchor(IOperation operation, IAssemblySymbol assembly)
    {
        return operation is ITypeOfOperation { TypeOperand: INamedTypeSymbol type }
            && SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, assembly);
    }

    private static void Report(OperationAnalysisContext context, DiagnosticDescriptor descriptor, SyntaxNode node, params object[] args)
    {
        context.ReportDiagnostic(Diagnostic.Create(descriptor, node.GetLocation(), args));
    }
}
