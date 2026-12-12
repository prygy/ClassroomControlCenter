using System.Text.Encodings.Web;
using System.Text.Json;
using ClassroomAgent;
using ClassroomAgent.Commands;
using ClassroomAgent.Logging;
using ClassroomAgent.Modules;
using ClassroomAgent.Security;
if (args.Length == 1 && args[0].Equals("--provision-secure-key", StringComparison.OrdinalIgnoreCase))
{
    Environment.ExitCode = SecureCommandSecurity.TryProvisionFromConsole() ? 0 : 1;
    return;
}

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<HttpCommandServer>();
builder.Services.AddSingleton<AppLockerModule>();
builder.Services.AddSingleton<DownloadScriptModule>();
builder.Services.AddSingleton<ICommandHandler>(sp => new DownloadScriptCommand(sp.GetRequiredService<DownloadScriptModule>(), false));
builder.Services.AddSingleton<ICommandHandler>(sp => new DownloadScriptCommand(sp.GetRequiredService<DownloadScriptModule>(), true));
builder.Services.AddSingleton<ICommandHandler>(sp => new AppLockerCommand(
    "AppLocker.Block", true, sp.GetRequiredService<AppLockerModule>()));
builder.Services.AddSingleton<ICommandHandler>(sp => new AppLockerCommand(
    "AppLocker.Unblock", false, sp.GetRequiredService<AppLockerModule>()));
builder.Services.AddWindowsService(o => o.ServiceName = "ClassroomAgent");
builder.Logging.AddProvider(new FileLoggerProvider(Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
    "ClassroomAgent", "Logs")));
builder.Services.AddSingleton<ICommandHandler, GetStatusCommand>();
builder.Services.AddSingleton<ICommandHandler, AgentUpdateCommand>();
builder.Services.AddSingleton<ICommandHandler, CloseWindowsCommand>();
builder.Services.AddSingleton<AgentAutoUpdateWorker>();
builder.Services.AddSingleton<ICommandHandler, CheckAgentUpdateCommand>();
builder.Services.AddSingleton<CommandDispatcher>();
builder.Services.AddHostedService<Worker>();
builder.Services.AddHostedService<AgentTraySupervisor>();
 builder.Services.AddHostedService(sp => sp.GetRequiredService<AgentAutoUpdateWorker>());
builder.Services.AddSingleton<PersonalizationModule>();
builder.Services.AddSingleton<ICommandHandler>(sp => new PersonalizationCommand(
    "Personalization.Block", true, sp.GetRequiredService<PersonalizationModule>()));
builder.Services.AddSingleton<ICommandHandler>(sp => new PersonalizationCommand(
    "Personalization.Unblock", false, sp.GetRequiredService<PersonalizationModule>()));
using var host = builder.Build();

// Локальная проверка команды без сети
if (args is ["--run", var command])
{
    var dispatcher = host.Services.GetRequiredService<CommandDispatcher>();
    var result = await dispatcher.DispatchAsync(command, new Dictionary<string, string>());
    Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    }));
    return;
}

host.Run();