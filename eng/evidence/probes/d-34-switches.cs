for (int i = 0; i < 5; i++) { Write(Name((Day)i)); Write(" "); Write(Kind(i)); Write(" "); WriteLine(Grade((char)('A' + i))); }
static string Name(Day d) => d switch { Day.Mon => "monday", Day.Tue or Day.Wed => "midweek", _ => "other" };
static int Kind(int n)
{
    switch (n)
    {
        case 0: return 10;
        case 1:
        case 2:
        {
            int doubled = n * 2;
            return doubled;
        }
        case int m when m % 2 == 1: return -m;
        default: break;
    }
    return 99;
}
static int Grade(char c)
{
    int score = 0;
    switch (c) { case 'A': score += 4; break; case 'B': score += 3; break; default: score--; break; }
    return score;
}
enum Day { Mon, Tue, Wed, Thu }
