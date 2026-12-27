# ChatArchiverBot

A Telegram bot that saves the messages and files of group chats to an archive.

It is one part of a system for processing data from chats. The bot only collects and stores: it records what arrives in a group and keeps it organized. Other parts of the system work with the finished archive.

## What the bot does

- Records the messages of a group: texts, replies, forwards, edits and service events.
- Saves files: photos, videos, documents, audio, voice and video messages, animations.
- Sorts everything into folders: one folder per chat, with files grouped by type and month.
- Copies the messages to a PostgreSQL database, so that they are easy to search.
- If the archive or the database is temporarily unavailable, keeps the data in a queue on disk and delivers it when the connection is back.
- Notifies administrators in Telegram about failures and when the recording of a chat stops.

## How to use it

1. An administrator of the bot adds it to a group, and recording starts from that moment. If the bot is added by anyone else, or by an anonymous group administrator, it leaves on its own.
2. To stop recording, remove the bot from the group. What has been collected stays. If an administrator adds the bot again, recording continues in the same folder.

### Administrators

Administrators add the bot to groups, receive its notifications and manage other administrators. There are two kinds:

- **Head administrators** are listed in the bot's settings. They are hidden: `/admins` does not show them, and the bot's commands can neither add nor remove them.
- **Regular administrators** are added through the bot. `/admins` shows them.

Both kinds have the same rights. When someone adds or removes an administrator, the bot tells the head administrators about it.

The commands work in a private chat with the bot:

- `/admins` — show the list;
- `/addadmin` — add a person: pick them with a button or give their numeric ID;
- `/deladmin <ID>` — remove a person. You cannot remove yourself.

The bot does not answer anyone else in a private chat.

## What is in the archive

```
<chat name>/
  messages/2026-12.jsonl       messages: one line of JSON is one event
  attachments/2026-12.jsonl    what happened to each file
  Фото/2026-12/...             photos
  Відео/2026-12/...            videos
  Документи/2026-12/...        documents
```

The names of the file folders and the bot's messages are in Ukrainian.

- The `file.path` field of a message line shows where its file is. The file itself arrives a little later.
- The state of a file is recorded in `attachments`: `saved` — saved completely, `too_large` — too large, `failed` — Telegram did not provide it.
- After a failure the same line may be written twice. Lines with the same `key` are duplicates.

## Limits

- The bot sees only what is sent after it was added to the group. Telegram does not show it messages from other bots.
- Telegram does not give bots files larger than 20 MB. Administrators are notified about each such file.
- Telegram does not tell bots about deleted messages, so they stay in the archive.
- For stickers only a record is kept, without the picture.
- If the bot is down for more than a day, some messages may be lost: Telegram keeps them for the bot for no longer than 24 hours.

## Setup

You need Docker (or .NET SDK 10), PostgreSQL, a bot token and a place for the archive: a folder on disk or a remote folder reachable over SFTP.

### 1. The bot in Telegram

Create a bot in @BotFather and turn its privacy mode off: `/setprivacy` → Disable. Otherwise the bot will not see ordinary group messages. Do this before you add the bot to any groups.

Every administrator has to open the bot and press Start, otherwise the bot cannot send them notifications.

### 2. The database

Create a separate user for the bot and three schemas that belong to it:

```sql
create schema archive     authorization bot_user;
create schema ops         authorization bot_user;
create schema archive_api authorization bot_user;
```

The bot creates the tables itself when it is run with `--migrate`.

### 3. Settings

| Setting | What it is |
|---|---|
| `Archiver__BotToken` | the bot token |
| `Archiver__Administrators__0` | the numeric Telegram ID of the head administrator; for more of them, add `__1`, `__2` |
| `Archiver__Database` | the PostgreSQL connection string |
| `Archiver__StateRoot` | the folder where the bot keeps the list of chats and the queue |
| `Archiver__Storage__Folder` | the archive folder |
| `Archiver__TimeZone` | the time zone; optional, `Europe/Kyiv` by default |

If something is missing, the bot does not start and names the missing setting. Keep the token, passwords and keys outside the repository.

### 4. Deployment with Docker

Work in a separate folder outside the repository. Create the file `archiver.env` in it:

```
Archiver__BotToken=<token>
Archiver__Administrators__0=<Telegram ID>
Archiver__Database=Host=<address>;Port=5432;Database=<database>;Username=<user>;Password=<password>
Archiver__StateRoot=/state
Archiver__Storage__Folder=/archive
```

The database address must be reachable from the container: inside it, `localhost` is the container itself.

Then run:

```bash
chmod 600 archiver.env
docker build -t chat-archiver <path to the repository>

# the container runs as user number 1654
mkdir -p state archive
sudo chown 1654:1654 state archive

# create or update the tables
docker run --rm --env-file archiver.env chat-archiver --migrate

# start the bot
docker run -d --name chat-archiver --restart unless-stopped --stop-timeout 30 \
  --env-file archiver.env \
  -v "$PWD/state:/state" -v "$PWD/archive:/archive" \
  chat-archiver
```

The line `Archiving started` should appear in `docker logs chat-archiver`.

### Archive in a remote folder

The archive can also be in a remote folder reachable over SFTP. In that case, set these instead of `Archiver__Storage__Folder`:

| Setting | What it is |
|---|---|
| `Archiver__Storage__Host` | the address |
| `Archiver__Storage__Port` | the port; optional, 22 by default |
| `Archiver__Storage__User` | the user |
| `Archiver__Storage__PrivateKeyFile` | the key file; a password can be set instead: `Archiver__Storage__Password` |
| `Archiver__Storage__HostKeyFingerprint` | the fingerprint of the remote side's key, `SHA256:...`; if the key is different, the bot does not connect |
| `Archiver__Storage__Root` | the archive folder as this user sees it, for example `/archive`; it must already exist |

The command `ssh-keyscan -t ed25519 <address> | ssh-keygen -lf -` shows the fingerprint. Compare it with the fingerprint you get from the administrator of the remote folder: the command alone cannot tell you that you reached the right machine. The user only needs permission to read, create and change files; permission to delete is not needed.

In Docker, the key file must belong to user 1654:

```bash
sudo chown 1654 sftp_key && sudo chmod 400 sftp_key
```

Add `-v "$PWD/sftp_key:/run/sftp_key:ro"` to the `docker run -d` command and `Archiver__Storage__PrivateKeyFile=/run/sftp_key` to `archiver.env`.

### Updating

1. Build the new image with the same `docker build` command.
2. Stop the bot: `docker stop chat-archiver`. Messages sent in the meantime are not lost: Telegram keeps them for up to 24 hours.
3. Run `--migrate`. If it fails, go back to the previous version: `docker start chat-archiver`.
4. Rename the old container: `docker rename chat-archiver chat-archiver-old`. Then start the new one with the same `docker run -d` command.
5. When `Archiving started` appears in `docker logs chat-archiver`, remove the old container: `docker rm chat-archiver-old`. If the new one does not start, go back to the old one: `docker rm -f chat-archiver`, then `docker rename chat-archiver-old chat-archiver`, then `docker start chat-archiver`.

Do not delete the `state` folder: it holds the list of chats and the messages that have not been delivered yet.

### Running without Docker

The same settings can be written to a JSON file outside the repository. On Windows, write paths with `/`.

```json
{
  "Archiver": {
    "BotToken": "<token>",
    "Administrators": [123456789],
    "Database": "Host=localhost;Database=<database>;Username=<user>;Password=<password>",
    "StateRoot": "<state folder>",
    "Storage": { "Folder": "<archive folder>" }
  }
}
```

```bash
export ARCHIVER_CONFIG=<path to the file>      # PowerShell: $env:ARCHIVER_CONFIG = "<path to the file>"
dotnet run --project src/ChatArchiverBot.Host -- --migrate
dotnet run --project src/ChatArchiverBot.Host
```

For development, create a separate bot. If two processes use the same token, they take messages away from each other.

## Checking the code

```bash
dotnet build
dotnet test -- --filter-not-trait "Category=Database"
```

Tests in the `Database` category need a separate database; its connection string is set in `CHATARCHIVER_TEST_DB`. Everything in that database is erased, so use only one made for tests.
