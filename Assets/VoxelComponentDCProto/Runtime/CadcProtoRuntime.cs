using UnityEngine;

namespace VoxelComponentDCProto
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProto");
        }
    }
}
