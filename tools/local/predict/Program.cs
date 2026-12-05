// dump    <manifest.json> <map.json: url to html file> <out.json>
// predict <manifest.json> <map.json> <evidence.json of a run on the live snapshot> <out.json> [roles folder] [roles folder of each earlier publish, oldest first]
// change  <the same arguments, with a roles folder>: what an assessment reads differently after each publish
if (args.Length >= 4 && args[0] == "dump") return Harness.Dump.Run(args);
if (args.Length >= 5 && args[0] == "predict") return await Harness.Predict.Run(args);
if (args.Length >= 6 && args[0] == "change") return await Harness.Predict.Run(args);
Console.Error.WriteLine("usage: dump <manifest> <map> <out> | predict <manifest> <map> <evidence> <out> [roles folder] [roles folder of each earlier publish, oldest first] | change <manifest> <map> <evidence> <out> <roles folder> [roles folder of each earlier publish, oldest first]");
return 2;
