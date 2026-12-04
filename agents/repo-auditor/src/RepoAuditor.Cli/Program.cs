using RepoAuditor.Cli;
using RepoAuditor.Cli.Reporting;
using RepoAuditor.Cli.Tools;

var interactive = ProgressReporter.IsInteractive(Console.IsOutputRedirected, Console.IsErrorRedirected, Environment.GetEnvironmentVariable);
return Application.Run(args, new ProcessRunner(), Console.Out, Console.Error, interactive);
