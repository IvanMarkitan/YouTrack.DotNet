using System.Text;

namespace YouTrack.DotNet.Sample.Scenarios;

/// <summary>
/// Base for one scenario in one folder. The folder supplies the group name and the
/// selector prefix; the class name supplies the rest, so
/// <c>Issues/SearchScenario.cs</c> is <c>issues.search</c>.
/// </summary>
public abstract class ScenarioBase : ISampleScenario
{
    protected ScenarioBase(string prefix, string group)
    {
        Name = $"{prefix}.{KebabCase(GetType().Name)}";
        Group = group;
    }

    public string Name { get; }

    public string Group { get; }

    public abstract string Description { get; }

    public virtual bool IsMutating => false;

    public abstract Task RunAsync(SampleContext context);

    private static string KebabCase(string typeName)
    {
        const string suffix = "Scenario";
        var name = typeName.EndsWith(suffix, StringComparison.Ordinal)
            ? typeName[..^suffix.Length]
            : typeName;

        var builder = new StringBuilder(name.Length + 4);
        for (var index = 0; index < name.Length; index++)
        {
            var current = name[index];
            if (char.IsUpper(current))
            {
                if (index > 0)
                {
                    builder.Append('-');
                }

                builder.Append(char.ToLowerInvariant(current));
            }
            else
            {
                builder.Append(current);
            }
        }

        return builder.ToString();
    }
}