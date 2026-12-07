#if NETSTANDARD2_0
namespace System.Runtime.CompilerServices;

/// <summary>
/// The marker the compiler puts on a <c>required</c> member. netstandard2.0 predates it, so the
/// analyzer-facing build declares it here.
/// </summary>
[AttributeUsage(AttributeTargets.All, Inherited = false, AllowMultiple = false)]
internal sealed class RequiredMemberAttribute : Attribute
{
}

/// <summary>The feature marker the compiler puts beside <see cref="RequiredMemberAttribute"/>.</summary>
[AttributeUsage(AttributeTargets.All, Inherited = false, AllowMultiple = false)]
internal sealed class CompilerFeatureRequiredAttribute : Attribute
{
    public const string RefStructs = nameof(RefStructs);
    public const string RequiredMembers = nameof(RequiredMembers);

    public CompilerFeatureRequiredAttribute(string featureName) => FeatureName = featureName;

    public string FeatureName { get; }

    public bool IsOptional { get; init; }
}
#endif