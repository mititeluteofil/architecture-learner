// One shared Postgres container; every test starts from TRUNCATEd tables.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
