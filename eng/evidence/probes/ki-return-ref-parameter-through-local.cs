int p = 1;
Get(ref p) = 5;
WriteLine(p);
static ref int Get(ref int p) { ref int r = ref p; return ref r; }
