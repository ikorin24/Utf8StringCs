using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Utf8StringCs.Analyzer;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class Utf8LiteralAnalyzer : DiagnosticAnalyzer
{
    private const string Category = "Utf8StringCs.Usage";

    public static readonly DiagnosticDescriptor NotUtf8Literal = new(
        id: "UTF8S001",
        title: "Argument must be a u8 literal",
        messageFormat: "'{0}' can only be used with a u8 literal (like \"literal\"u8)",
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

    public static readonly DiagnosticDescriptor InvalidPackedLiteral = new(
        id: "UTF8S003",
        title: "Argument must be a valid packed UTF-8 literal",
        messageFormat: "The argument of '{0}' must be a constant string in the packed UTF-8 literal format",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InternalMethodCall = new(
        id: "UTF8S004",
        title: "Method is for generated code only",
        messageFormat: "'{0}' can only be called from the generated code",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(NotUtf8Literal, MethodReference, InvalidPackedLiteral, InternalMethodCall);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var utf8String = compilationContext.Compilation.GetTypeByMetadataName(Utf8LiteralSyntax.Utf8StringMetadataName);
            compilationContext.RegisterOperationAction(ctx => AnalyzeInvocation(ctx, utf8String), OperationKind.Invocation);
            compilationContext.RegisterOperationAction(ctx => AnalyzeMethodReference(ctx, utf8String), OperationKind.MethodReference);
        });
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, INamedTypeSymbol? utf8String)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (IsAsUtf8Literal(method))
        {
            var literal = GetArgument(invocation, 0);
            if (literal is null || IsUtf8Literal(literal.Value) == false)
            {
                Report(context, NotUtf8Literal, literal?.Value.Syntax ?? invocation.Syntax, method.Name);
            }
        }
        else if (IsFromPackedLiteral(method, utf8String))
        {
            if (IsInLiteralClass(context.ContainingSymbol) == false)
            {
                Report(context, InternalMethodCall, invocation.Syntax, method.Name);
            }
            var packed = GetArgument(invocation, 0);
            if (packed is null || packed.Value.ConstantValue is not { HasValue: true, Value: string value } || PackedLiteralFormat.IsValid(value) == false)
            {
                Report(context, InvalidPackedLiteral, packed?.Value.Syntax ?? invocation.Syntax, method.Name);
            }
        }
    }

    private static void AnalyzeMethodReference(OperationAnalysisContext context, INamedTypeSymbol? utf8String)
    {
        var reference = (IMethodReferenceOperation)context.Operation;
        var method = reference.Method;
        if (IsAsUtf8Literal(method) || IsFromPackedLiteral(method, utf8String))
        {
            Report(context, MethodReference, reference.Syntax, method.Name);
        }
    }

    private static bool IsAsUtf8Literal(IMethodSymbol method)
    {
        var original = method.ReducedFrom ?? method;
        return original.Name == Utf8LiteralSyntax.AsUtf8LiteralMethodName
            && IsLiteralClass(original.ContainingType);
    }

    private static bool IsLiteralClass(INamedTypeSymbol? type)
    {
        return type is not null
            && type.Name == Utf8LiteralSyntax.LiteralClassName
            && type.ContainingType is null
            && type.ContainingNamespace is { ContainingNamespace.IsGlobalNamespace: true, Name: Utf8LiteralSyntax.Namespace };
    }

    private static bool IsInLiteralClass(ISymbol? symbol)
    {
        var type = symbol as INamedTypeSymbol ?? symbol?.ContainingType;
        while (type?.ContainingType is not null)
        {
            type = type.ContainingType;
        }
        return IsLiteralClass(type);
    }

    private static bool IsFromPackedLiteral(IMethodSymbol method, INamedTypeSymbol? utf8String)
    {
        return utf8String is not null
            && method.Name == Utf8LiteralSyntax.FromPackedLiteralMethodName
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

    private static bool IsUtf8Literal(IOperation operation)
    {
        return IsUtf8LiteralOperation(operation) && Utf8LiteralSyntax.TryGetValue(operation.Syntax, out _);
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

    private static void Report(OperationAnalysisContext context, DiagnosticDescriptor descriptor, SyntaxNode node, params object[] args)
    {
        context.ReportDiagnostic(Diagnostic.Create(descriptor, node.GetLocation(), args));
    }
}
