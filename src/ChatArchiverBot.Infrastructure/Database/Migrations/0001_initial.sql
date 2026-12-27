create table archive.chats (
    folder            text        primary key,
    chat_id           bigint      not null,
    previous_chat_ids bigint[]    not null default '{}',
    title             text        not null,
    is_active         boolean     not null,
    added_by          bigint      not null,
    added_at          timestamptz not null,
    updated_at        timestamptz not null default now()
);

create table archive.messages (
    folder      text        not null,
    month       text        not null,
    line_offset bigint      not null,
    event       text        not null,
    chat_id     bigint      not null,
    msg_id      bigint,
    kind        text,
    date        timestamptz not null,
    edit_date   timestamptz,
    sender_id   bigint,
    sender_name text,
    text        text,
    entry       jsonb       not null,
    saved_at    timestamptz not null,
    indexed_at  timestamptz not null default now(),
    primary key (folder, month, line_offset)
);

create index messages_chat_date on archive.messages (chat_id, date);

create table archive.ingest_state (
    folder     text        not null,
    month      text        not null,
    position   bigint      not null,
    updated_at timestamptz not null default now(),
    primary key (folder, month)
);

create table ops.log (
    id         bigint generated always as identity primary key,
    logged_at  timestamptz not null,
    level      text        not null,
    category   text        not null,
    event_id   integer     not null,
    event_name text,
    message    text        not null,
    fields     jsonb,
    exception  text
);

create index log_logged_at on ops.log (logged_at);

create table ops.incidents (
    id            bigint generated always as identity primary key,
    kind          text        not null,
    subject       text        not null,
    event         text        not null,
    occurred_at   timestamptz not null,
    first_seen_at timestamptz not null,
    occurrences   integer     not null,
    reason        text        not null
);

create index incidents_occurred_at on ops.incidents (occurred_at);
