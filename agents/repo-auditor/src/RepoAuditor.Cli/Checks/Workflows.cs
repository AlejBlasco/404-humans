using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace RepoAuditor.Cli.Checks;

/// <summary>A command or action used by a workflow step, without YAML or shell comments.</summary>
public sealed record WorkflowStep(string File, long Line, string Text);

public sealed record Workflow(string File, IReadOnlySet<string> Triggers, IReadOnlyList<WorkflowStep> Steps, bool CallsOtherWorkflows)
{
    public bool RunsOnPullRequest => Triggers.Contains("pull_request") || Triggers.Contains("pull_request_target");
}

public sealed record WorkflowSet(IReadOnlyList<Workflow> Workflows, IReadOnlyList<string> Unreadable)
{
    public static WorkflowSet Read(RepositorySnapshot repository)
    {
        var workflows = new List<Workflow>();
        var unreadable = new List<string>();
        foreach (var file in repository.Matching([".github/workflows/*.yml", ".github/workflows/*.yaml"]))
        {
            try
            {
                workflows.Add(Parse(file, repository.ReadText(file)));
            }
            catch (YamlException)
            {
                unreadable.Add(file);
            }
        }

        return new WorkflowSet(workflows, unreadable);
    }

    private static Workflow Parse(string file, string content)
    {
        var yaml = new YamlStream();
        yaml.Load(new StringReader(content));
        var root = yaml.Documents.Count > 0 ? yaml.Documents[0].RootNode as YamlMappingNode : null;

        var triggers = new HashSet<string>(StringComparer.Ordinal);
        var steps = new List<WorkflowStep>();
        var callsOtherWorkflows = false;

        switch (Child(root, "on"))
        {
            case YamlScalarNode scalar:
                triggers.Add(scalar.Value ?? "");
                break;
            case YamlSequenceNode sequence:
                triggers.UnionWith(sequence.OfType<YamlScalarNode>().Select(n => n.Value ?? ""));
                break;
            case YamlMappingNode mapping:
                triggers.UnionWith(mapping.Children.Keys.OfType<YamlScalarNode>().Select(n => n.Value ?? ""));
                break;
        }

        if (Child(root, "jobs") is YamlMappingNode jobs)
        {
            foreach (var job in jobs.Children.Values.OfType<YamlMappingNode>())
            {
                callsOtherWorkflows |= Child(job, "uses") is not null;
                if (Child(job, "steps") is not YamlSequenceNode jobSteps)
                {
                    continue;
                }

                foreach (var step in jobSteps.OfType<YamlMappingNode>())
                {
                    if (Child(step, "uses") is YamlScalarNode uses)
                    {
                        steps.Add(new WorkflowStep(file, uses.Start.Line, uses.Value ?? ""));
                    }

                    if (Child(step, "run") is YamlScalarNode run)
                    {
                        var commands = (run.Value ?? "").Split('\n').Where(l => !l.TrimStart().StartsWith('#'));
                        steps.Add(new WorkflowStep(file, run.Start.Line, string.Join('\n', commands)));
                    }
                }
            }
        }

        return new Workflow(file, triggers, steps, callsOtherWorkflows);
    }

    private static YamlNode? Child(YamlMappingNode? node, string key) =>
        node is not null && node.Children.TryGetValue(new YamlScalarNode(key), out var value) ? value : null;
}
