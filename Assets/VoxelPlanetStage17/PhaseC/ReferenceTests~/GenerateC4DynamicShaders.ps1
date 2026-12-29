$ErrorActionPreference='Stop'
$dir=(Resolve-Path 'Assets/VoxelPlanetStage17/PhaseC/Resources').Path
function Replace-Required([string]$text,[string]$from,[string]$to,[int]$expected=1) {
    $count=([regex]::Matches($text,[regex]::Escape($from))).Count
    if($count -ne $expected){throw "Expected $expected occurrences, found $count for $from"}
    return $text.Replace($from,$to)
}
function Write-New([string]$name,[string]$text) {
    $bytes=[Text.UTF8Encoding]::new($false).GetBytes($text)
    $f=[IO.File]::Open("$dir/$name",[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
    try{$f.Write($bytes,0,$bytes.Length)}finally{$f.Dispose()}
}
$h=[IO.File]::ReadAllText("$dir/StageCHierarchy.compute")
$h=Replace-Required $h 'int _Capacity, _GroupCount, _Level, _TargetLevel, _Mode, _Reverse, _Round, _Balancing;' 'int _Capacity, _GroupCount, _Level, _TargetLevel, _Mode, _Reverse, _Round, _Balancing, _DispatchBase;'
$h=Replace-Required $h 'if(_PreviousState[1]==0)return false;' 'if(_PreviousState[5]==0 || _PreviousState[1]!=0)return false;'
$h=Replace-Required $h 'uint i=id.x;' 'uint i=id.x+(uint)_DispatchBase;' 3
$h=Replace-Required $h 'if(id.x<(uint)_Capacity && (_Balancing==0 || _State[4]!=0)) v=_Marks[id.x];' 'uint i=id.x+(uint)_DispatchBase;`n    if(i<(uint)_Capacity && (_Balancing==0 || _State[4]!=0)) v=_Marks[i];'.Replace('`n',"`n")
$h=Replace-Required $h 'if(id.x<(uint)_Capacity) _Offsets[id.x]=Scan[lane]-v;' 'if(i<(uint)_Capacity) _Offsets[i]=Scan[lane]-v;'
$h=Replace-Required $h '_Groups[group.x]=Scan[255];' '_Groups[group.x+(uint)_DispatchBase/256]=Scan[255];'
$h=Replace-Required $h 'if(total>((uint)_Capacity-count)/8) { _State[1]=ERROR_CAPACITY; return; }' @'
if(total>(0xffffffffu-count)/8) { _State[1]=ERROR_CHILD_RANGE; _State[7]=8; return; }
    uint required=count+total*8;
    _State[6]=max(_State[6],required);
    if(required>(uint)_Capacity) { _State[1]=ERROR_CAPACITY; _State[7]=1; return; }
'@
$h=Replace-Required $h 'if(_State[1]==0 && _State[5]!=0 && id.x<_State[0])_PreviousNodes[id.x]=_Nodes[id.x];' 'uint i=id.x+(uint)_DispatchBase;`n    if(_State[1]==0 && _State[5]!=0 && i<_State[0])_PreviousNodes[i]=_Nodes[i];'.Replace('`n',"`n")
$n=[IO.File]::ReadAllText("$dir/StageCNeighbors.compute")
$n=Replace-Required $n 'int _Capacity, _GroupCount, _PairCapacity, _Reverse;' 'int _Capacity, _GroupCount, _PairCapacity, _Reverse, _DispatchBase;'
$n=Replace-Required $n 'uint i=id.x;' 'uint i=id.x+(uint)_DispatchBase;' 3
$n=Replace-Required $n 'uint v=id.x<(uint)_Capacity?_Counts[id.x]:0;' 'uint i=id.x+(uint)_DispatchBase;`n    uint v=i<(uint)_Capacity?_Counts[i]:0;'.Replace('`n',"`n")
$n=Replace-Required $n 'if(id.x<(uint)_Capacity)_Offsets[id.x]=Scan[lane]-v;' 'if(i<(uint)_Capacity)_Offsets[i]=Scan[lane]-v;'
$n=Replace-Required $n '_Groups[group.x]=Scan[255];' '_Groups[group.x+(uint)_DispatchBase/256]=Scan[255];'
$n=Replace-Required $n 'if(_TreeState[4]!=0 && id.x<(uint)_Capacity)_BalanceMarks[id.x]=0;' 'uint i=id.x+(uint)_DispatchBase;`n    if(_TreeState[4]!=0 && i<(uint)_Capacity)_BalanceMarks[i]=0;'.Replace('`n',"`n")
$n=Replace-Required $n 'uint total=_NeighborState[2];' 'uint total=_NeighborState[2]; _NeighborState[3]=total;'
$l=[IO.File]::ReadAllText("$dir/StageC4Leaves.compute")
$l=Replace-Required $l 'int _Capacity, _GroupCount, _LeafCapacity;' 'int _Capacity, _GroupCount, _LeafCapacity, _DispatchBase;'
$l=Replace-Required $l 'Inclusive(lane,IsLeaf(id.x));' 'Inclusive(lane,IsLeaf(id.x+(uint)_DispatchBase));'
$l=Replace-Required $l '_LeafGroups[group.x]=Scan[255];' '_LeafGroups[group.x+(uint)_DispatchBase/256]=Scan[255];'
$l=Replace-Required $l '_LeafState[0]=0;_LeafState[1]=0;' '_LeafState[0]=0;_LeafState[1]=0;_LeafState[2]=total;_LeafState[3]=0;'
$l=Replace-Required $l '_LeafState[1]=1;_TreeState[1]=1;return;' '// Leaf overflow is reported independently of the tree and contacts.`n            _LeafState[1]=1;return;'.Replace('`n',"`n")
$l=Replace-Required $l 'uint leaf=IsLeaf(id.x);' 'uint i=id.x+(uint)_DispatchBase;`n    uint leaf=IsLeaf(i);'.Replace('`n',"`n")
$l=Replace-Required $l '_LeafGroups[group.x]+Scan[lane]-1' '_LeafGroups[group.x+(uint)_DispatchBase/256]+Scan[lane]-1'
$l=Replace-Required $l '_Leaves[dst]=id.x;' '_Leaves[dst]=i;'
$s=[IO.File]::ReadAllText("$dir/StageCStats.compute")
$s=Replace-Required $s 'int _Capacity;' 'int _Capacity, _PreviousCapacity, _DispatchBase;'
$s=Replace-Required $s 'if(_PreviousState[1]==0)return false;' 'if(_PreviousState[5]==0 || _PreviousState[1]!=0)return false;'
$s=Replace-Required $s 'uint i=id.x;' 'uint i=id.x+(uint)_DispatchBase;' 2
$s=Replace-Required $s 'if(_PreviousState[1]!=0 && _TreeState[1]==0 && i<(uint)_Capacity && i<_PreviousState[0])' 'if(_PreviousState[5]!=0 && _PreviousState[1]==0 && _TreeState[1]==0 && i<(uint)_PreviousCapacity && i<_PreviousState[0])'
Write-New 'StageC4DynamicHierarchy.compute' $h
Write-New 'StageC4DynamicNeighbors.compute' $n
Write-New 'StageC4DynamicLeaves.compute' $l
Write-New 'StageC4DynamicStats.compute' $s
