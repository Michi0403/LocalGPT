using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
await DocsFilterCase.VerifyAsync(timeout.Token);
TrainingChecks.Verify();
