Vec<int> scores = [90, 85];
ref var top = ref scores[0];
scores.Add(70);                  // could reallocate and invalidate `top`
top = 100;

var a = new Node(1);
var b = a;                       // ownership moves to `b`
WriteLine(a.Value);

var log = File.Create("run.log").Unwrap();   // forgot `using var`
_ = log.WriteAll("hi\n");
return 0;

class Node(int v) { public int Value = v; }
