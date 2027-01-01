#if DEBUG
namespace System.Runtime.CompilerServices
{
    // .NET 3.5 has it not, and the compiler asks only for the name: a parameter marked with it gets the code that was written for another one.
    [AttributeUsage(AttributeTargets.Parameter)]
    internal sealed class CallerArgumentExpressionAttribute : Attribute
    {
        public CallerArgumentExpressionAttribute(string parameterName) { }
    }
}
#endif
