using RepoAuditor.Cli.Checklist;

namespace RepoAuditor.Cli.Checks;

public interface ICheck
{
    string Id { get; }

    CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType);
}
