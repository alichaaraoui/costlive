using CostLive.FakeRevit;

var options = DriverOptions.Parse(args, out var error);
if (options is null)
{
    if (error is not null) Console.Error.WriteLine(error);
    (error is null ? Console.Out : Console.Error).WriteLine(DriverOptions.Usage);
    return error is null ? 0 : 2;
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true; // let the driver disconnect cleanly
    cts.Cancel();
};

await using var driver = new Driver(options);
return await driver.RunAsync(cts.Token);
