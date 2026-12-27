-- The copy of the messages no longer follows month files line by line: it takes the pieces of
-- the outbox, and a message is told apart by its key, the same key the lines carry. A piece that
-- is copied twice changes nothing.
--
-- Written to fail rather than to lose: with rows in the table the new column cannot be added,
-- and the whole migration is rolled back.
drop table archive.ingest_state;

alter table archive.messages drop constraint messages_pkey;
alter table archive.messages drop column line_offset;
alter table archive.messages add column key text not null;
alter table archive.messages add primary key (key);
