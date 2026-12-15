-- A blue/green swap on the test database: cnmm and cnmm_next change places, under the same address and name,
-- as a customer's swap looks to PxWebApi. Run it again to swap back. Then call /reindex (demo-stack/dev/README.md).
alter database cnmm allow_connections false;
select pg_terminate_backend(pid, 5000) from pg_stat_activity where datname = 'cnmm';
alter database cnmm rename to cnmm_swap;
alter database cnmm_next rename to cnmm;
alter database cnmm_swap rename to cnmm_next;
alter database cnmm_next allow_connections true;
