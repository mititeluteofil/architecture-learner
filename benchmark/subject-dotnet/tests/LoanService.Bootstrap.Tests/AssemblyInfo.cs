// One shared Postgres and Kafka; AtomicityTest alters tables, so tests must not overlap.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
