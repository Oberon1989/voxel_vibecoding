// V3 GPU prototype - analytic test fields.
// Isolated. Not used by production.

float V3Field(float3 p, int mode, float4 P0, float4 P1)
{
    if (mode == 0) // plane: through P0.xyz, normal P1.xyz
    {
        return dot(p - P0.xyz, P1.xyz);
    }
    if (mode == 1) // sphere: center P0.xyz, radius P0.w
    {
        float3 d = p - P0.xyz;
        return dot(d, d) - P0.w * P0.w;
    }
    if (mode == 2) // torus: center P0.xyz, major P0.w, minor P1.x, axis z
    {
        float3 d = p - P0.xyz;
        float r = sqrt(d.x * d.x + d.y * d.y) - P0.w;
        return r * r + d.z * d.z - P1.x * P1.x;
    }
    if (mode == 3) // two spheres: (P0.xyz,P0.w) and (P1.xyz,P1.w)
    {
        float3 a = p - P0.xyz;
        float3 b = p - P1.xyz;
        return min(dot(a, a) - P0.w * P0.w, dot(b, b) - P1.w * P1.w);
    }
    if (mode == 4) // cos-product in x,y: cos(pi*f*(x-cx))*cos(pi*f*(y-cy)) + bias
    {
        float cx = P0.x;
        float cy = P0.y;
        float bias = P0.w;
        float f = P1.x;
        return cos(3.14159265 * f * (p.x - cx)) * cos(3.14159265 * f * (p.y - cy)) + bias;
    }
    if (mode == 5) // sum of sines, pseudo-random field
    {
        return sin(P0.x * p.x + P0.y) + sin(P0.z * p.y + P0.w) + sin(P1.x * p.z + P1.y) + P1.z;
    }
    if (mode == 6) // saddle: (x-cx)^2 + (y-cy)^2 - (z-cz)^2 - P0.w
    {
        float3 d = p - P0.xyz;
        return d.x * d.x + d.y * d.y - d.z * d.z - P0.w;
    }
    if (mode == 7) // cylinder along z: center P0.xyz, radius P0.w
    {
        float3 d = p - P0.xyz;
        return d.x * d.x + d.y * d.y - P0.w * P0.w;
    }
    if (mode == 8) // thin shell between sphere P0 and inner sphere P1
    {
        float3 a = p - P0.xyz;
        float3 b = p - P1.xyz;
        return max(dot(a, a) - P0.w * P0.w, -(dot(b, b) - P1.w * P1.w));
    }
    if (mode == 9) // flat disk: max(plane, sphere) -> closed shape with planar face
    {
        float3 d = p - P0.xyz;
        float pl = dot(d, P1.xyz);
        return max(pl, dot(d, d) - P0.w * P0.w);
    }
    if (mode == 10) // two nearby planes (thin slab) along z: |z-cz| - t
    {
        float dz = p.z - P0.z;
        return P0.w - abs(dz);
    }
    if (mode == 11) // 3D checkerboard + bias P0.x: cos(pi x)cos(pi y)cos(pi z) + bias
    {
        return cos(3.14159265 * p.x) * cos(3.14159265 * p.y) * cos(3.14159265 * p.z) + P0.x;
    }
    if (mode == 12) // quadratic-in-(y,z) times cos(pi x), coefficients in P0.xyz,P1.xyz
    {
        float u = p.y - 3.0;
        float v = p.z - 3.0;
        float q = P0.x * u * u + P0.y * v * v + P0.z * u * v + P1.x * u + P1.y * v + P1.z;
        return cos(3.14159265 * p.x) * q;
    }
    return 1.0;
}
