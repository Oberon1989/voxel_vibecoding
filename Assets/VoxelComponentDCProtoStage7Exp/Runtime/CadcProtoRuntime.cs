using UnityEngine;

namespace VoxelComponentDCProtoStage7Exp
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProtoStage7Exp");
        }
    }
}
