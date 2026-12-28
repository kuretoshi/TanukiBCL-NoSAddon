param([Parameter(Mandatory=$true)][string]$ZipPath)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.Drawing
$taskArchive=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $ZipPath).Path)
try {
    $taskEntry=$taskArchive.GetEntry('MoreCosmic/Contents.json')
    if(!$taskEntry){throw 'MoreCosmic/Contents.json is missing.'}
    $taskReader=[IO.StreamReader]::new($taskEntry.Open())
    try {$taskDefinition=$taskReader.ReadToEnd() | ConvertFrom-Json} finally {$taskReader.Dispose()}
    foreach($taskCategory in @('hats','visors')) {
      foreach($taskHat in $taskDefinition.$taskCategory) {
        $taskHero=$taskHat.Package -eq 'TanukiHeroes'
        $taskZipline=$taskHat.Name -like '*Zipline'
        if($taskHero -and (!$taskHat.Main -or !$taskHat.Climb -or !$taskHat.ClimbDown -or (!$taskZipline -and !$taskHat.Move))){
            throw ('Missing hero motion entry: '+$taskHat.Name)
        }
        foreach($taskPose in @('Main','Climb','ClimbDown','Move','EnterVent')) {
            if(!$taskHat.$taskPose){continue}
            $taskPath='MoreCosmic/'+$taskCategory+'/'+$taskHat.$taskPose.Address
            $taskImageEntry=$taskArchive.GetEntry($taskPath)
            if(!$taskImageEntry){throw ('Missing image at NoS ZIP-loader path: '+$taskPath)}
            $taskStream=$taskImageEntry.Open()
            $taskImage=[Drawing.Bitmap]::new($taskStream)
            try {
                $taskFrames=if($taskHat.$taskPose.Length){[int]$taskHat.$taskPose.Length}else{1}
                if($taskImage.Width -ne (300*$taskFrames) -or $taskImage.Height -ne 375 -or $taskImage.GetPixel(0,0).A -ne 0){throw ('Invalid dimensions/transparency: '+$taskPath)}
                if($taskHero) {
                    $taskExpected=if($taskPose -eq 'Move' -or ($taskPose -eq 'Main' -and $taskZipline)){12}elseif($taskPose -eq 'Climb'){13}elseif($taskPose -eq 'ClimbDown'){6}else{1}
                    if($taskFrames -ne $taskExpected){throw ('Unexpected hero frame count: '+$taskPose)}
                    $taskSync=[int]($taskPose -in @('Move','Climb'))
                    if($taskHat.FPS -ne 12 -or [int]$taskHat.$taskPose.AnimSync -ne $taskSync){throw ('Incorrect hero timing: '+$taskPath)}
                } elseif($taskFrames -gt 1 -and $taskHat.$taskPose.AnimSync -ne 1){
                    throw 'Animated poses must sync to the native animation cycle.'
                }
            } finally {$taskImage.Dispose();$taskStream.Dispose()}
            Write-Output ('PASS '+$taskHat.Name+' '+$taskPose+' native ZIP path / '+$taskFrames+' x 300x375 / alpha')
        }
      }
    }
    foreach($taskKind in @('Super','Evil')){
        $taskPath='Resources/Heroes/'+$taskKind+'Zipline.png'
        $taskStream=$taskArchive.GetEntry($taskPath).Open()
        $taskImage=[Drawing.Bitmap]::new($taskStream)
        try {
            if($taskImage.Width -ne 3600 -or $taskImage.Height -ne 375 -or $taskImage.GetPixel(0,0).A -ne 0){throw ('Invalid zipline: '+$taskPath)}
        } finally {$taskImage.Dispose();$taskStream.Dispose()}
        Write-Output ('PASS '+$taskKind+' zipline / 12 x 300x375 / alpha')
    }
} finally {$taskArchive.Dispose()}
