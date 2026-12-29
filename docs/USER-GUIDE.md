# ToDon't Export: User Guide

ToDon't Export saves a copy of your Microsoft To Do lists onto your computer.
Microsoft is closing To Do on June 30, 2027. After that, your lists are gone unless you saved them.

**It can only READ your lists. It never changes or deletes anything in Microsoft To Do.**

This guide goes step by step. It is written so a helper can read it aloud over the phone.

---

## Contents

1. [Before you start](#1-before-you-start)
2. [Download the right file](#2-download-the-right-file)
3. [Start the program](#3-start-the-program): [Windows](#on-windows) · [Mac](#on-a-mac) · [Linux](#on-linux)
4. [Answer three questions](#4-answer-three-questions)
5. [Sign in to Microsoft](#5-sign-in-to-microsoft)
6. [Choose your lists](#6-choose-your-lists)
7. [Wait while your lists are saved](#7-wait-while-your-lists-are-saved)
8. [Finished: what you have now](#8-finished-what-you-have-now)
9. [What cannot be saved](#9-what-cannot-be-saved)
10. [Afterwards](#10-afterwards)
11. [If something goes wrong](#11-if-something-goes-wrong)
12. [For the helper](#12-for-the-helper)

---

## 1. Before you start

You need:

1. A computer with Windows, a Mac, or Linux, connected to the internet.
2. The email address and password of the Microsoft account that has your To Do lists.
   If you use a code on your phone to sign in, keep your phone nearby.
3. About 10 to 20 minutes. Big lists with many attached files can take longer.

Good to know:

- The program asks you a few questions. **Pressing Enter always picks the suggested answer.**
  The suggested answers save everything, which is the safest choice for a backup.
- **To stop at any time, type `q` and press Enter.** Nothing is changed in Microsoft To Do.
- You can run it again as often as you like. Each run makes a new folder.

---

## 2. Download the right file

Go to **<https://todont-export.com>** and click the button that matches your computer.
(All files are also on the [Releases page](https://github.com/cvopicka/todont-export/releases/latest).)

| Your computer | The file is called |
|---|---|
| Windows (most PCs) | `todont-export-<version>-win-x64.zip` |
| Windows on an ARM chip (for example Surface Pro X, some Copilot+ PCs) | `todont-export-<version>-win-arm64.zip` |
| Mac with an Apple chip (M1, M2, M3, M4 or newer) | `todont-export-<version>-osx-arm64.zip` |
| Mac with an Intel chip (most Macs from before 2021) | `todont-export-<version>-osx-x64.zip` |
| Linux on a normal PC | `todont-export-<version>-linux-x64.tar.gz` |
| Linux on an ARM board (for example a Raspberry Pi with a 64-bit system) | `todont-export-<version>-linux-arm64.tar.gz` |

`<version>` is a number like `0.1.0`.

**Not sure which Windows you have?**

1. Open **Settings**, then **System**, then **About**.
2. Look at **System type**. It says either "x64-based processor" (most PCs) or "ARM-based processor".

**Not sure which Mac you have?**

1. Click the **Apple menu** (top left), then **About This Mac**.
2. If it says **Chip: Apple M…**, you have an Apple chip.
   If it says **Processor: … Intel …**, you have an Intel chip.

**Your browser may warn you about the download.**
That is because this is a small free program that few people download.

- **Microsoft Edge** may say the file "isn't commonly downloaded".
  1. Point at the download and click the **three dots (…)**.
  2. Click **Keep**.
  3. Click **Show more**, then **Keep anyway**.
- **Google Chrome** may say the file is "suspicious" or "unverified".
  Click the download's **three dots (⋮)**, then **Download anyway** or **Keep**.

---

## 3. Start the program

The program runs in a plain text window. It has no buttons: you read, type an answer, and
press **Enter**.

### On Windows

1. Open your **Downloads** folder.
2. **Unblock the zip file first.** Windows marks every downloaded file as "from the internet".
   Removing that mark now means Windows does not stop the program later.
   1. **Right-click** the zip file you downloaded and choose **Properties**.
   2. On the **General** tab, at the bottom, tick the **Unblock** box.
      (If there is no Unblock box, the file is already unblocked. Just go on.)
   3. Click **OK**.
3. **Right-click** the zip file again and choose **Extract All…**, then click **Extract**.
   A new folder opens, named `todont-export-<version>`.
4. **Double-click** `todont-export` (it may show as `todont-export.exe`).
5. If you skipped step 2, Windows may show a blue box that says **"Windows protected your PC"**.
   This is normal for small free programs that are not signed by a big company.
   1. Click **More info**.
   2. Click **Run anyway**.
6. A text window opens with the welcome screen. Continue with [step 4](#4-answer-three-questions).

**If Windows says "Smart App Control blocked…"** and there is no "Run anyway" button:
Smart App Control is a strict setting on some Windows 11 computers. It does not allow
programs like this one. Please do **not** turn it off just for this. Instead, use a different
computer, or ask your helper.

### On a Mac

> **The Mac versions start correctly.** That was checked automatically on a Mac with an Apple
> chip and on a Mac with an Intel chip. The first-time warning steps below follow Apple's own
> instructions, but no Mac user has confirmed them yet. If you try it on a Mac, please tell us
> how it went, even if it just worked, on the project's
> [Issues page](https://github.com/cvopicka/todont-export/issues).

1. Open your **Downloads** folder in the Finder.
   Safari usually unpacks the zip file for you. If you see a zip file instead of a folder,
   double-click the zip file.
2. Open the folder `todont-export-<version>`.
3. **Double-click** `todont-export`.
4. The first time, the Mac says it was **not opened** (or "cannot be opened") because Apple
   could not check it. This is normal for small free programs that are not signed by Apple.
   1. Click **Done** (or **OK**). Do **not** click "Move to Trash".
   2. Open the **Apple menu**, then **System Settings**, then **Privacy & Security**.
   3. Scroll down to **Security**. Next to the message about `todont-export`, click **Open Anyway**.
   4. Type your Mac password (or use Touch ID) if asked.
   5. If the Mac asks again, click **Open Anyway**.
5. A **Terminal** window opens with the welcome screen. Continue with [step 4](#4-answer-three-questions).

You only have to do the "Open Anyway" steps the first time.

On an older Mac you may instead see "cannot be opened because the developer cannot be verified".
Then hold down the **Control** key, click `todont-export`, choose **Open**, and click **Open** again.

### On Linux

1. Open a terminal in the folder where you downloaded the file.
2. Unpack it and start it:

   ```
   tar xzf todont-export-<version>-linux-x64.tar.gz
   ./todont-export-<version>/todont-export
   ```

   (Use `linux-arm64` instead of `linux-x64` if that is the file you downloaded.)

---

## 4. Answer three questions

First you see the **welcome screen**. It explains what will happen. Press **Enter** to start.

Then you answer three questions. **Pressing Enter picks the suggested answer.**

| Question | What it means | Enter picks |
|---|---|---|
| **1. Finished tasks** | Save tasks you already checked off, too? Type `y` (yes) or `n` (no). | Yes, save them |
| **2. Attached files** | Save files attached to tasks, such as photos or documents? With `n`, each file's name and size is still written down. | Yes, save them |
| **3. Copies you can read** | Extra copies that are easy to read: `1` = web page, `2` = spreadsheet, `3` = plain text, `4` = all three, `0` = none. Combine with commas, for example `1,2`. | The web page |

After that, the program shows **"Your choices"**, so you can check them.
If something is not right, type `q` to stop and start again. Nothing has been read or saved yet.

---

## 5. Sign in to Microsoft

The program explains the sign-in, then says **"Press Enter to open your browser"**.
Press Enter. Your browser opens Microsoft's own sign-in page.

**Your password goes only to Microsoft. The program never sees it.**

In the browser you will see these pages:

1. **"Choose an account"** or **"Sign in"**: choose or type the Microsoft account that has your
   To Do lists, and sign in as usual.
2. **"Are you trying to sign in to ToDon't Export?"**: this is normal. If you downloaded the
   program from the official download page, click **Continue**.
3. **The first time only: "Let this app access your info?"**
   - It names **ToDon't Export** and says **"Read your tasks and plans"**.
   - It is marked **unverified**. That is because this is a small free program, not an app from
     a big company.
   - It may say the publisher has not provided links to their terms. That is also normal.
   - Click **Accept**.

   "Read" is the only permission the program asks for. It cannot change or delete anything.
4. A page that says **"You are signed in"**. You can close that browser tab and go back to the
   program's window.

### Signing in with a code instead

If the browser does not open, or you type `c` while the program waits, you can sign in with a
code instead. This works on **any** device, for example your phone:

1. On your phone or any computer, open the web address the program shows.
2. Type the code the program shows.
3. Sign in with the Microsoft account that has your To Do lists.
4. Microsoft may ask again whether ToDon't Export may read your tasks, even if you already
   agreed in the browser. This is normal. Click **Accept**.

The program's window continues by itself when you are done. The code works for about 15 minutes.

---

## 6. Choose your lists

The program now shows all your lists, with a number in front of each.
Lists marked **(shared with you)** were made by someone else and shared with you.
They are saved like your own lists.

| To save… | Type |
|---|---|
| All lists (suggested) | just press **Enter** |
| Only your own lists | `m` |
| Only lists shared with you | `s` |
| Some lists | their numbers, for example `1,3,5-7` (`5-7` means 5, 6 and 7) |

You can combine letters and numbers. For example, `s,1` saves the shared lists plus list 1.
The letters `m` and `s` are only offered when you have both kinds of lists.

**The program then names every list it will save**, one by one, so you can check them.

---

## 7. Wait while your lists are saved

The program reads your lists from Microsoft and saves them. It shows each list as it goes,
for example `[3/11] Groceries`.

- **Keep the window open until it says "Finished".**
- Big lists, or lists with many attached files, can take a few minutes.

Two things may happen along the way. Both are normal:

- **"Please sign in again"**: a Microsoft sign-in lasts about an hour. If saving takes longer,
  the program asks you to sign in again. Press Enter; usually you only need to choose your
  account. Everything saved so far is kept.
- **"No connection to Microsoft"**: check that the computer is online (for example, that Wi-Fi
  is on), then press Enter to try again. Everything saved so far is kept.

---

## 8. Finished: what you have now

The program shows **"Finished"**, how much it saved, and where the folder is.
Then it asks **"Open the folder now?"**. Press Enter to open it.

The folder is inside your **Documents** folder. Its name starts with `ms-todo-export-`,
followed by the date and time, for example `ms-todo-export-20261201-160000`.
(The time in the name is UTC, the world standard time, so it may differ from your clock.)

What is in the folder:

| File or folder | What it is |
|---|---|
| `todo-lists.html` | **Start here.** A web page with all your lists. Double-click it to open it in your browser. |
| `lists` | The same copies again, one file per list, for printing or sharing just one list. |
| `todo-lists.csv` | (If you chose it.) A spreadsheet with one row per task. Opens in Excel, Numbers or LibreOffice. |
| `todo-lists.md` | (If you chose it.) The same as plain text. Opens in any text editor. |
| `attachments` | The files that were attached to your tasks. |
| `export.json` | Your complete lists and tasks, for other programs to import. Keep it, even if you never open it. |
| `manifest.json` | A checklist that shows whether any file was later changed or damaged. |

**In the web page:** your open tasks come first. Finished tasks are folded away under
**"Finished"**: click it to see them.

**To make a PDF:** open the web page, choose **Print**, then choose **Save as PDF** as the printer.
Unfold the finished tasks first if you want them in the PDF.

---

## 9. What cannot be saved

Microsoft does not give any program these things, so nothing can save them:

- **List groups** (folders that hold several lists). The lists themselves are saved.
- **My Day.** The tasks are saved in their own lists.
- **Who a list is shared with.**
- **Your own sort order** (the order you dragged tasks into).
- **Planner tasks** that show up in To Do. Those belong to Microsoft Planner.

**Files attached to lists that someone else shared with you** cannot be saved either.
Microsoft does not allow it. The tasks themselves are saved, and the program tells you how many
were affected. To keep those files, open the tasks in Microsoft To Do and save the files
yourself, or ask the person who shared the list.

---

## 10. Afterwards

1. **Keep the folder safe.** It holds your private information. Do not share it with people you
   do not trust. A copy on a USB stick or in your own cloud storage is a good backup.
2. **The program's sign-in has already ended.** It cannot read your lists anymore unless you run
   it again. If you also want to take away its permission completely:
   1. Go to <https://account.microsoft.com/privacy/app-access>.
   2. Sign in, find **ToDon't Export**, and remove it.
3. **To remove the program**, delete its folder (`todont-export-<version>`) and the file you
   downloaded. Your saved lists are in a different folder and stay.

---

## 11. If something goes wrong

The program never shows technical errors. It always says what happened and what to do.
Nothing it does can change or delete anything in Microsoft To Do.

| You see | What to do |
|---|---|
| "Windows protected your PC" | Click **More info**, then **Run anyway**. Next time, unblock the zip file before extracting it. See [Windows](#on-windows). |
| The Mac says it was not opened | Use **Open Anyway** in System Settings. See [Mac](#on-a-mac). |
| The browser does not open | Type `c` and press Enter, then [sign in with a code](#signing-in-with-a-code-instead). |
| "Microsoft says access was not allowed" | Cancel or Deny was clicked. Press Enter to try again and click **Accept** this time. |
| "The sign-in took too long" | Press Enter to try again. |
| "No lists found" | You may have signed in with a different Microsoft account. Start the program again and choose the account that has your lists. |
| "Your lists could not be read" | Check that the computer is online, wait a few minutes, and start again. |
| "Your lists could not be saved" | The disk may be full. Free up some space and start again. |
| "Note: … could not be read from Microsoft and was skipped" | Everything else was saved. Running the program again later often fixes this. |
| A folder whose name ends in `-incomplete` | A run that was stopped before it finished. It is not a complete copy. You can delete it. The program never deletes anything by itself. |

---

## 12. For the helper

Tips for walking someone through it by phone:

- Every screen says what is happening and what Enter does. Ask the person to **read the
  screen aloud**; it is written for that.
- "Type q and press Enter" stops the program at any question. Nothing changes in Microsoft.
- If the browser sign-in is awkward on their computer, the **code sign-in** lets them (or you,
  if they agree) sign in on a phone instead.

Checking the download (optional): the download page has a file named `SHA256SUMS` with the
checksum of every download. Put it in the same folder as the download, then:

- **Windows (PowerShell):** `Get-FileHash .\todont-export-<version>-win-x64.zip` and compare
  the hash with the matching line in `SHA256SUMS` (upper or lower case does not matter).
- **Mac:** `shasum -a 256 -c SHA256SUMS --ignore-missing`
- **Linux:** `sha256sum -c SHA256SUMS --ignore-missing`

Options when starting it from a terminal:

| Option | What it does |
|---|---|
| `--help` | Explains the program and its files. |
| `--version` | Shows the version. |
| `--details` | If something unexpected goes wrong, also shows technical details. |

More details:

- `export.json` uses Microsoft Graph's own format. Items that could not be read are listed
  at the end under `"problems"`, with the technical reason.
- The program keeps the sign-in only in memory, never on disk. It writes no log file.
- On Mac and Linux, the export folder can only be opened by the person's own user account.
