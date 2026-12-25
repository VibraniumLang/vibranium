int k = Code();
WriteLine(k is 'A');
switch (k)
{
    case 'A':
        WriteLine(1);
        break;
    default:
        WriteLine(2);
        break;
}
static int Code() => 65;
