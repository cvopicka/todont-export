using TodontExport.Core.SignIn;

namespace TodontExport.Cli;

/// <summary>The sign-in screens: browser first, a code as the fallback, plain words for every problem.</summary>
public static class SignInScreens
{
    /// <summary>First sign-in. Returns the access token (memory only).</summary>
    public static async Task<string> SignInAsync(ConsoleUi ui, ISignIn signIn)
    {
        ui.Heading("Signing in to Microsoft");
        ui.Say("When you press Enter, your browser opens Microsoft's sign-in page. There:");
        ui.Item("1.", "Choose the Microsoft account that has your To Do lists.");
        ui.Item("2.", "Microsoft may ask \"Are you trying to sign in to ToDon't Export?\". Click Continue.");
        ui.Item("3.", "The first time, Microsoft asks if ToDon't Export may \"Read your tasks and plans\". It is marked \"unverified\" because this is a small free program, not an app from a big company. Click Accept.");
        ui.Item("4.", "When the page says \"You are signed in\", come back to this window.");
        ui.Blank();
        ui.Say("Your password goes only to Microsoft. This program never sees it.");
        ui.Blank();
        await ui.PressEnterToAsync("open your browser").ConfigureAwait(false);
        return await SignInLoopAsync(ui, signIn).ConfigureAwait(false);
    }

    /// <summary>Called when Microsoft says the sign-in expired (after about an hour).</summary>
    public static async Task<string?> SignInAgainAsync(ConsoleUi ui, ISignIn signIn)
    {
        ui.Heading("Please sign in again");
        ui.Say("Microsoft wants you to sign in again. This is normal: a sign-in only lasts about an hour.");
        ui.Say("Everything read so far is kept. Your browser will open again. Usually you only need to choose your account.");
        ui.Blank();
        await ui.PressEnterToAsync("open your browser").ConfigureAwait(false);
        string token = await SignInLoopAsync(ui, signIn).ConfigureAwait(false);
        ui.Say("Thank you. Continuing where we were...");
        return token;
    }

    private static async Task<string> SignInLoopAsync(ConsoleUi ui, ISignIn signIn)
    {
        bool useCode = false;
        while (true)
        {
            SignInResult result = useCode
                ? await WithCodeAsync(ui, signIn).ConfigureAwait(false)
                : await WithBrowserAsync(ui, signIn).ConfigureAwait(false);

            if (result.AccessToken is string token)
            {
                ui.Blank();
                ui.Say("You are signed in.");
                return token;
            }

            ui.Blank();
            switch (result.Problem)
            {
                case SignInProblem.Canceled:
                    useCode = true; // the person typed c while waiting for the browser
                    continue;
                case SignInProblem.BrowserUnavailable:
                    ui.Say("A browser could not be opened from here. No problem: you can sign in with a code instead, on this computer or on any other device, such as your phone.");
                    useCode = true;
                    continue;
                case SignInProblem.Denied:
                    ui.Say("Microsoft says access was not allowed. This happens when Cancel or Deny is clicked. Without your OK, this program cannot read your lists.");
                    break;
                case SignInProblem.TimedOut:
                    ui.Say("The sign-in took too long, so it was stopped for safety.");
                    break;
                case SignInProblem.NoConnection:
                    ui.Say("This computer could not reach Microsoft. Please check that it is connected to the internet.");
                    break;
                default:
                    ui.Say("Microsoft did not accept the sign-in. Please try again. If this keeps happening, ask the person who helps you with this program.");
                    break;
            }
            string typed = await ui.AskAsync(useCode
                ? "Press Enter to try again with a code, or type b to use the browser (q = stop): "
                : "Press Enter to try again in your browser, or type c to use a code instead (q = stop): ").ConfigureAwait(false);
            string answer = typed.Trim().ToLowerInvariant();
            if (answer == "c")
            {
                useCode = true;
            }
            else if (answer == "b")
            {
                useCode = false;
            }
        }
    }

    private static async Task<SignInResult> WithBrowserAsync(ConsoleUi ui, ISignIn signIn)
    {
        ui.Blank();
        ui.Say("Your browser is opening. Finish signing in there, then come back to this window.");
        ui.Say("If your browser did not open, or you would rather use a code, type c and press Enter.");
        using var stopSignIn = new CancellationTokenSource();
        Task<SignInResult> signInTask = signIn.SignInWithBrowserAsync(stopSignIn.Token);
        string? typed = await WaitWhileListeningAsync(ui, signInTask, stopSignIn, "c").ConfigureAwait(false);
        return typed == "c" ? SignInResult.Failure(SignInProblem.Canceled) : await signInTask.ConfigureAwait(false);
    }

    private static async Task<SignInResult> WithCodeAsync(ConsoleUi ui, ISignIn signIn)
    {
        using var stopSignIn = new CancellationTokenSource();
        Task<SignInResult> signInTask = signIn.SignInWithCodeAsync(
            info =>
            {
                ui.Heading("Sign in with a code");
                ui.Item("1.", $"On this computer or on any other device, such as your phone, open this address in a browser: {info.VerificationUri}");
                ui.Item("2.", $"Type this code: {info.UserCode}");
                ui.Item("3.", "Sign in with the Microsoft account that has your To Do lists. If Microsoft asks whether ToDon't Export may read your tasks, click Accept.");
                ui.Blank();
                ui.Say($"This window continues by itself when you are done. The code works for about {Math.Max(1, (int)info.ExpiresIn.TotalMinutes)} minutes.");
            },
            stopSignIn.Token);
        await WaitWhileListeningAsync(ui, signInTask, stopSignIn, escapeWord: null).ConfigureAwait(false);
        return await signInTask.ConfigureAwait(false);
    }

    /// <summary>
    /// Waits for the sign-in to finish while still reacting to typing: a quit word stops the
    /// program, <paramref name="escapeWord"/> (if any) cancels the sign-in and is returned.
    /// </summary>
    private static async Task<string?> WaitWhileListeningAsync(
        ConsoleUi ui, Task<SignInResult> signInTask, CancellationTokenSource stopSignIn, string? escapeWord)
    {
        using var stopReading = new CancellationTokenSource();
        while (true)
        {
            if (signInTask.IsCompleted)
            {
                return null;
            }
            Task<string> lineTask = ui.NextLineAsync(stopReading.Token);
            if (await Task.WhenAny(signInTask, lineTask).ConfigureAwait(false) == signInTask)
            {
                await stopReading.CancelAsync().ConfigureAwait(false);
                try
                {
                    // A line typed ahead belongs to the next question: put it back.
                    ui.PushBack(await lineTask.ConfigureAwait(false));
                }
                catch (Exception e) when (e is OperationCanceledException or InputEndedException)
                {
                    // Expected: we stopped waiting for typing.
                }
                return null;
            }

            string typed;
            try
            {
                typed = (await lineTask.ConfigureAwait(false)).Trim().ToLowerInvariant();
            }
            catch (InputEndedException)
            {
                await signInTask.ConfigureAwait(false); // no more typing possible; just wait
                return null;
            }
            if (ConsoleUi.IsQuit(typed))
            {
                await stopSignIn.CancelAsync().ConfigureAwait(false);
                await signInTask.ConfigureAwait(false);
                throw new UserQuitException();
            }
            if (escapeWord is not null && typed == escapeWord)
            {
                await stopSignIn.CancelAsync().ConfigureAwait(false);
                await signInTask.ConfigureAwait(false);
                return escapeWord;
            }
            // Anything else (e.g. an extra Enter) is ignored while we wait.
        }
    }
}
