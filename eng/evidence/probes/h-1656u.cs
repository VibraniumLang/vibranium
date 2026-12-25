using var f = File.Create("/tmp/x").Unwrap();
f = File.Create("/tmp/y").Unwrap();
