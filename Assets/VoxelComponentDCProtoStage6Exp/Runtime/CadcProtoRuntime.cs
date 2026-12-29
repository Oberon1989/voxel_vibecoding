using UnityEngine;

namespace VoxelComponentDCProtoStage6Exp
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProtoStage6Exp");
        }
    }
}
