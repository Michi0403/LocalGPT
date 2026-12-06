# Council publication recovery on graceful shutdown

Two independently measured contextual trial runs published a terminal answer to the ordinary Council journal. After the application shut down gracefully and a new process reopened the same profile, the spool reported `Interrupted` with an empty answer. The receipt includes both run IDs and the hashes of the published and reopened answers.

A separate two-process Kestrel control first checkpointed an unfinished Council and a future completed Council as running. It then completed the second Council and held the debounced background writer until application disposal. On the original build, both reopened as `Interrupted`. With the fix, the second reopened as `Completed` with the exact published answer hash. The unfinished Council reopened as `Interrupted` in both builds. Each reader used a newly started process on its own test profile.

The maintained `tests/OneWireInteraction/CouncilSpoolerShutdown.cs` control covers the same delayed write for successful, failed and unfinished runs. Its encompassing OneWire interaction suite exited 0 against the fixed Release assembly. The suite also emitted a database logger shutdown warning after its assertions. The separate Kestrel control directly checked the persisted Council checkpoint.

The change flushes the latest dirty, bounded Council checkpoint on graceful disposal. Abrupt process termination and storage failure remain outside this check. The ongoing contextual comparison retained its original frozen binary and arm schedule.

See [the machine receipt](spool-shutdown-receipt-20261206.json) for the application hashes, process pairs and outcomes.
