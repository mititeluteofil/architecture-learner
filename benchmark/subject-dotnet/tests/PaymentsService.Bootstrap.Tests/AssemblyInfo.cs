// One shared Postgres and Kafka, and tests that start whole applications: tests must not overlap.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
