using Shapes;
using Sq = Shapes.Square;
using static Shapes.Tools;
WriteLine(Area(new Sq(3)));
WriteLine(Shapes.Inner.Deep.Id);
WriteLine(new Outer.Nested(8).V);
namespace Shapes
{
    readonly struct Square(int side) { public int Side => side; }
    static class Tools { public static int Area(Square s) => s.Side * s.Side; }
    namespace Inner { static class Deep { public const int Id = Base + 1; private const int Base = 41; } }
}
class Outer { public class Nested(int v) { public int V = v; } }
