using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AxiosNet.SourceGen
{
    /// <summary>生成器各分部共用的语义模型小工具。</summary>
    internal static class SymbolExtensions
    {
        /// <summary>file-local 类型（C# 11 的 <c>file</c> 修饰符）：其它文件里的生成代码无法引用。</summary>
        public static bool IsFileLocal(this INamedTypeSymbol symbol)
        {
            foreach (var reference in symbol.DeclaringSyntaxReferences)
            {
                // class / struct / interface / record / enum 都是 BaseTypeDeclarationSyntax，delegate 单独一类。
                var modifiers = reference.GetSyntax() switch
                {
                    BaseTypeDeclarationSyntax declaration => declaration.Modifiers,
                    DelegateDeclarationSyntax declaration => declaration.Modifiers,
                    _ => default,
                };

                foreach (var modifier in modifiers)
                {
                    if (modifier.ValueText == "file")
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>类型是否含类型参数（递归看数组元素、泛型实参与外层类型）：含则无法烘焙出具体形状。</summary>
        /// <param name="type">待判定的类型。</param>
        public static bool ContainsTypeParameter(this ITypeSymbol type)
        {
            switch (type)
            {
                case ITypeParameterSymbol:
                    return true;

                case IArrayTypeSymbol array:
                    return array.ElementType.ContainsTypeParameter();

                case INamedTypeSymbol named:
                    foreach (var argument in named.TypeArguments)
                    {
                        if (argument.ContainsTypeParameter())
                        {
                            return true;
                        }
                    }

                    return named.ContainingType is not null && named.ContainingType.ContainsTypeParameter();

                default:
                    return false;
            }
        }
    }
}
