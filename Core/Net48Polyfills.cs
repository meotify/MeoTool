using System.Collections.Generic;

namespace System
{
    internal static class MathF
    {
        public static float Abs(float x) => Math.Abs(x);
        public static float CopySign(float x, float y) => y < 0f ? -Math.Abs(x) : Math.Abs(x);
        public static float Sin(float x) => (float)Math.Sin(x);
        public static float Cos(float x) => (float)Math.Cos(x);
        public static float Asin(float x) => (float)Math.Asin(x);
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
        public static float Sqrt(float x) => (float)Math.Sqrt(x);
        public static float Max(float x, float y) => Math.Max(x, y);
        public static float Floor(float x) => (float)Math.Floor(x);
        public static float Exp(float x) => (float)Math.Exp(x);
    }

    internal static class Net48Extensions
    {
        public static void Deconstruct<TKey, TValue>(this KeyValuePair<TKey, TValue> kvp, out TKey key, out TValue value)
        {
            key = kvp.Key;
            value = kvp.Value;
        }
    }
}

namespace FromCam.Core
{
    internal static class Compat
    {
        public static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
        public static double Clamp(double v, double min, double max) => v < min ? min : (v > max ? max : v);

        public static byte[] MakeNops(int count)
        {
            var buf = new byte[count];
            for (int i = 0; i < count; i++) buf[i] = 0x90;
            return buf;
        }
    }
}

namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
    internal sealed class RequiredMemberAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.All, AllowMultiple = true, Inherited = false)]
    internal sealed class CompilerFeatureRequiredAttribute : Attribute
    {
        public CompilerFeatureRequiredAttribute(string featureName) => FeatureName = featureName;
        public string FeatureName { get; }
        public bool IsOptional { get; init; }
        public const string RefStructs = nameof(RefStructs);
        public const string RequiredMembers = nameof(RequiredMembers);
    }
}

namespace System.Diagnostics.CodeAnalysis
{
    [AttributeUsage(AttributeTargets.Constructor, AllowMultiple = false, Inherited = false)]
    internal sealed class SetsRequiredMembersAttribute : Attribute { }
}
