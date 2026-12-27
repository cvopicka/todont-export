namespace TodontExport.Core.SignIn;

/// <summary>The small pages shown in the browser tab after Microsoft sends the person back.</summary>
internal static class SignInPages
{
    public static string Success { get; } = Page(
        "You are signed in",
        "You are signed in.",
        "You can close this tab and go back to the ToDon't Export window.",
        "ToDon't Export can only read your To Do lists. It cannot change or delete anything.");

    public static string Failure { get; } = Page(
        "Sign-in did not finish",
        "Sign-in did not finish.",
        "Please go back to the ToDon't Export window. It explains what to do next.",
        "Nothing was read, and nothing was changed.");

    private static string Page(string title, string heading, string line1, string line2) => $$"""
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{{title}} - ToDon't Export</title>
        <style>
          body { font-family: system-ui, -apple-system, "Segoe UI", Roboto, sans-serif; background: #f4f6f8;
                 color: #1d2125; margin: 0; padding: 3rem 1rem; }
          main { max-width: 32rem; margin: 0 auto; background: #fff; border-radius: 12px; padding: 2rem;
                 box-shadow: 0 2px 8px rgba(0,0,0,.08); }
          h1 { font-size: 1.6rem; margin-top: 0; }
          p { font-size: 1.15rem; line-height: 1.5; }
          .small { color: #555; font-size: 1rem; }
        </style>
        </head>
        <body>
        <main>
          <h1>{{heading}}</h1>
          <p>{{line1}}</p>
          <p class="small">{{line2}}</p>
        </main>
        </body>
        </html>
        """;
}
