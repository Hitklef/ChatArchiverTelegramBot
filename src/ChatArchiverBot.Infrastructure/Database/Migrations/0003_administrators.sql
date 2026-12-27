-- Administrators added through the bot. The super administrators are not here: they live in
-- the settings of the server and nowhere else.
create table archive.administrators (
    user_id  bigint      primary key,
    name     text        not null,
    added_by bigint      not null,
    added_at timestamptz not null
);

-- Who changed the list, whom it concerned, and when. Rows are only ever added.
create table archive.administrator_changes (
    id         bigserial   primary key,
    action     text        not null check (action in ('added', 'removed')),
    user_id    bigint      not null,
    name       text        not null,
    changed_by bigint      not null,
    changed_at timestamptz not null
);
