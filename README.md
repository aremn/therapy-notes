# Therapy notes

Windows application that turns a therapy session into a structured report. Speech recognition runs on the therapist's computer, and personal data is replaced with aliases before any text is sent to a cloud model.

Used in production by psychotherapists. An hour of audio is processed in about four minutes. This is a cleaned copy with no session data, credentials or server code.

![Session report](docs/report.png)

*An invented session. The window is rendered by a [test](tests/dotnet/MainWindowTests.cs).*

## Data flow

```mermaid
flowchart LR
    subgraph PC[Therapist's computer]
        M[Microphone and system audio] --> G[GigaAM speech recognition]
        G --> D[Merged dialogue]
        D --> N[PII redaction]
        N --> K[(Alias map)]
    end
    N -->|text with aliases| C[Cloud model]
    C -->|report with aliases| V[Report view]
    K --> V
```

- **Two audio tracks.** The therapist and the client are recorded separately, so speakers are known without diarization.
- **Reversible redaction.** Names, organizations, places, emails, phones, links, dates and addresses become aliases such as `[PERSON_1]`. One value keeps one alias through the session, and the map stays on the computer. Questions to the assistant are redacted the same way, and names return only in the window.
- **Fails closed.** If redaction fails or returns a different number of lines, processing stops and nothing is uploaded.
- **A recording is never lost silently.** One controller owns the recording. The session stays with the client who was selected at the start, and progress of an earlier session cannot hide that recording is on. If a microphone is unplugged or the disk is full, recording stops with a warning and the part before it is kept.
- **Audio does not pile up.** The two tracks are deleted once the transcript is saved. After a failure they stay in the application folder.
- **The language model may only fix spelling.** If it changes the number of lines, a speaker or an alias, its text is discarded.
- **Local files are replaced in one step.** A crash during a save leaves the old file, and an unreadable session list stops the save and is never overwritten.
- **Logs hold no session text.** They record sizes, timings and errors only.

WPF on .NET 9, NAudio, SQLite, GigaAM, Natasha and Supabase.

## Build

Requires Windows, the .NET 9 SDK, Python 3.11 and a C++ compiler with CMake, which `kenlm` needs for the speech model's language model.

```powershell
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
dotnet build AudioRecorderTrayApp.csproj -c Release
```

Set `SUPABASE_URL` and `SUPABASE_ANON_KEY` before starting. `GEMINI_API_KEY` enables text enhancement. `UPDATE_FEED_URL` is optional. Choose the Python environment in the settings. Models download on first use.

Reports need Supabase tables and Edge Functions that are not included.

```powershell
dotnet test tests/dotnet/Tests.csproj
.\.venv\Scripts\python.exe -m pip install pytest
.\.venv\Scripts\python.exe -m pytest tests/python
```

## Code

| Path | Contents |
| --- | --- |
| `Audio/` | Microphone and system audio capture |
| `Services/` | Transcription, redaction, storage and upload |
| `Core/` | Settings, model downloads and service clients |
| `Windows/` | WPF views |
| `natasha_redact.py`, `gigaam_server.py` | Entity detection and speech recognition |

## Limits

- Entity recognition misses some names. Redaction lowers the risk but does not make text anonymous.
- The alias map is an unencrypted JSON file in the user's profile. It relies on Windows account and disk protection.
