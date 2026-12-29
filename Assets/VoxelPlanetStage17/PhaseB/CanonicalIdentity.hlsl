// StructuredBuffer layout. Eight uint32 words, 32 bytes per key.
// Ownership is two consecutive keys, 64 bytes. No bit-packed coordinates.
struct Stage17BKey
{
    uint kind;
    uint x;
    uint y;
    uint z;
    uint a;
    uint span;
    uint ordinal;
    uint reserved;
};
struct Stage17BOwnership
{
    Stage17BKey feature;
    Stage17BKey owner;
};
uint Stage17BWord(Stage17BKey k, uint i)
{
    if (i == 0) return k.kind;
    if (i == 1) return k.x;
    if (i == 2) return k.y;
    if (i == 3) return k.z;
    if (i == 4) return k.a;
    if (i == 5) return k.span;
    if (i == 6) return k.ordinal;
    return k.reserved;
}
bool Stage17BEqual(Stage17BKey a, Stage17BKey b)
{
    for (uint i = 0; i < 8; ++i) if (Stage17BWord(a,i) != Stage17BWord(b,i)) return false;
    return true;
}
bool Stage17BLess(Stage17BKey a, Stage17BKey b)
{
    for (uint i = 0; i < 8; ++i)
    {
        uint x = Stage17BWord(a,i), y = Stage17BWord(b,i);
        if (x != y) return x < y;
    }
    return false;
}
uint Stage17BHash(Stage17BKey k)
{
    uint h = 2166136261u;
    for (uint i = 0; i < 8; ++i)
    {
        uint w = Stage17BWord(k,i);
        for (uint j = 0; j < 4; ++j) { h = (h ^ (w & 255u)) * 16777619u; w >>= 8; }
    }
    return h;
}
bool Stage17BWidth(uint level, out uint width)
{
    width = 0;
    if (level < 5 || level > 13) return false;
    width = 1u << (13u - level);
    return true;
}
