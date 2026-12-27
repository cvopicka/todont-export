using System.Text;
using TodontExport.Cli;
using TodontExport.Core;
using TodontExport.Core.Export;
using TodontExport.Core.Graph;
using TodontExport.Core.Platform;
using TodontExport.Core.SignIn;

Console.OutputEncoding = Encoding.UTF8;

if (args.Contains("--version"))
{
    Console.WriteLine($"{AppInfo.Name} {AppInfo.Version}");
    return 0;
}
if (args.Contains("--help") || args.Contains("-h") || args.Contains("/?"))
{
    Screens.Help(Console.Out);
    return 0;
}
bool showDetails = args.Contains("--details");

Console.CancelKeyPress += (_, _) => Screens.Stopped(Console.Out);

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(100) };
http.DefaultRequestHeaders.UserAgent.ParseAdd($"todont-export/{AppInfo.Version}");
ServiceEndpoints endpoints = ServiceEndpoints.Production;
var signIn = new MicrosoftSignIn(http, endpoints, new SystemBrowser());

var ui = ConsoleUi.ForRealConsole();
try
{
    await Screens.WelcomeAsync(ui, OutputLocation.FindUnfinished(OutputLocation.DefaultBaseFolder()));
    ExportOptions options = await Screens.AskOptionsAsync(ui);
    Screens.Summary(ui, options, OutputLocation.DefaultBaseFolder());

    var graph = new GraphReader(
        http,
        endpoints,
        await SignInScreens.SignInAsync(ui, signIn),
        _ => SignInScreens.SignInAgainAsync(ui, signIn),
        onWaiting: wait => ui.Say($"Microsoft asked us to slow down a little. Waiting {Math.Ceiling(wait.TotalSeconds)} seconds..."),
        onConnectionLost: _ => Screens.ConnectionLostAsync(ui));

    ui.Blank();
    ui.Say("Reading the names of your lists from Microsoft...");
    IReadOnlyList<TodoListInfo> lists;
    try
    {
        lists = await TodoLists.ReadAllAsync(graph, CancellationToken.None);
    }
    catch (GraphException)
    {
        Screens.CouldNotReadLists(ui);
        await Screens.GoodbyeAsync(ui);
        return 1;
    }
    if (lists.Count == 0)
    {
        Screens.NoLists(ui);
        await Screens.GoodbyeAsync(ui);
        return 1;
    }

    options = options with { ListIds = await ListScreens.ChooseListsAsync(ui, lists) };

    ExportResult? result = await ExportScreens.RunAsync(ui, graph, lists, options, OutputLocation.DefaultBaseFolder());
    if (result is null)
    {
        await Screens.GoodbyeAsync(ui);
        return 1;
    }
    await ExportScreens.FinishedAsync(ui, result, options, new SystemBrowser());
    await Screens.GoodbyeAsync(ui);
    return 0;
}
catch (UserQuitException e)
{
    if (!e.Explained)
    {
        Screens.UserStopped(ui);
    }
    await Screens.GoodbyeAsync(ui);
    return 2;
}
catch (InputEndedException)
{
    Screens.Stopped(Console.Out);
    return 1;
}
catch (Exception e)
{
    // Last safety net: plain words, never a stack trace (unless --details).
    Screens.UnexpectedError(ui, e, ExportScreens.UnfinishedFolder, showDetails);
    await Screens.GoodbyeAsync(ui);
    return 3;
}
