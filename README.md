# Therapy notes

Windows application that turns a therapy session in Russian into a structured report. Speech recognition runs on the therapist's computer, and personal data is replaced with aliases before any text is sent to a cloud model.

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
- **A recording is never lost silently.** One controller owns the recording. The session stays with the client who was selected at the start, and progress of an earlier session cannot hide that recording is on. If a microphone is unplugged or the disk is full, recording stops with a warning and the part before it is kept. If the program or Windows closes during a session, the recording is processed at the next start.
- **A failed upload can be repeated.** The session is saved on the computer first. If it did not reach the server, its page says so and has a button to send it again.
- **Audio does not pile up.** The two tracks are deleted once the transcript is saved. After a failure they stay in the application folder and the next start tries again.
- **Each call is asked about once.** A call lasts while its program holds the microphone, so silence or another browser tab does not bring the question back during a session.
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

## How much does the redaction miss?

The entity model was trained on news, and recognised speech looks different: names in lower case, phones and house numbers in words. So names and places are looked up in a morphological dictionary first, and numbers said in words are read as digits. `evals/redaction.py` counts an item as missed if one letter of it stays visible.

| 6 invented sessions, 78 items | Hidden | Hidden without need |
| --- | --- | --- |
| Entity model as it was used before | 13 (16.7%) | 29 |
| Now | 72 (92.3%) | 4 |

| People | Places | Phones | Emails | Dates | Addresses | Organizations |
| --- | --- | --- | --- | --- | --- | --- |
| 31 of 32 | 12 of 12 | 5 of 5 | 4 of 4 | 8 of 8 | 6 of 6 | 6 of 11 |

Organizations are the weak place: "завод Салют" and "клиника Медси" stayed in the text. A clinic can list its own in `Configuration/organizations.json`.

A language model wrote the sessions and marked the personal data in them, so real speech can give another result. The rules were tuned on 18 other sessions (`evals/redaction-dev.txt`, 96.2%) and not changed after this run.

```powershell
.\.venv\Scripts\python.exe evals/redaction.py evals/redaction-test.txt
```

## Code

| Path | Contents |
| --- | --- |
| `Audio/` | Microphone and system audio capture |
| `Services/` | Transcription, redaction, storage and upload |
| `Core/` | Settings, model downloads and service clients |
| `Windows/` | WPF views |
| `natasha_redact.py`, `gigaam_transcribe.py` | Entity detection and speech recognition |

## Limits

- Redaction misses about one item in thirteen in the measurement above. It lowers the risk but does not make text anonymous.
- Texts, names and reports of sessions are encrypted on the computer for the Windows user (DPAPI). Session titles and the client list are not, and a program started by the same user can read everything. The recording is a plain WAV file until its transcript is saved. After a crash, plain copies made for the scripts stay in the temporary folder until the next start.
