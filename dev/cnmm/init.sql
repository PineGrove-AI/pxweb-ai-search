-- Run by PostgreSQL on the test database's first start (compose.cnmm.yml): PxWeb's login, and the two releases,
-- release 1 as cnmm, the one PxWebApi reads, and release 2 as cnmm_next, to swap to (swap.sql).
create role pxweb login password 'pxweb';
create database cnmm;
create database cnmm_next;
\c cnmm
\i /cnmm/release-1.sql
grant usage on schema cnmm to pxweb;
grant select on all tables in schema cnmm to pxweb;
\c cnmm_next
\i /cnmm/release-2.sql
grant usage on schema cnmm to pxweb;
grant select on all tables in schema cnmm to pxweb;
