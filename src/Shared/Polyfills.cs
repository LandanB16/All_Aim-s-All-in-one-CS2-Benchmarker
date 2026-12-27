// Types that newer C# needs and .NET Framework does not have. With them, init, record and [^1] work.
#if !NET5_0_OR_GREATER
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}

namespace System
{
    internal readonly struct Index
    {
        readonly int value; readonly bool fromEnd;
        public Index(int value, bool fromEnd = false) { this.value = value; this.fromEnd = fromEnd; }
        public int GetOffset(int length) => fromEnd ? length - value : value;
        public static implicit operator Index(int value) => new(value);
    }
}
#endif
