$migrateReceipt = $legacyReceipts.GetMethod('Restore',$static)
$oldKey = "${id}:chemist_progress_2026_11_06"
$source = $store.modData[$savedKey] | ConvertFrom-Json -AsHashtable
$null = $store.modData.Remove($savedKey)
$source.Remove('CertificationGuideDelivered')
$source.BooksDelivered = @($false,$false,$true,$true,$false)
$source.BooksUnlocked = @($false,$false,$true,$true,$false)
$source.StockDay=7; $source.StockVisit=2; $source.StockTier=4
$source.StockItemIds=@('PE_raw_pe_immunivax','PE_raw_pe_immunivax','black_injector')
$source.StockOfferedIds=@('PE_raw_pe_immunivax')
$source.IndependentField='retained'
$store.modData[$oldKey] = $source | ConvertTo-Json -Depth 8
$migrateReceipt.Invoke($null,@())
$receipt = $read.Invoke($null,@())
Check (!$receipt.CertificationGuideDelivered -and $receipt.CertifierSale.Placed -and !$store.modData.ContainsKey($oldKey)) 'Old note milestones leave the guide eligible and retain doctor stock'
Check ($receipt.StockOfferedIds.Count -eq 1 -and $receipt.StockCancelledIds.Count -eq 1 -and $receipt.StockCancelledIds[0] -ceq 'PE_raw_pe_immunivax' -and $receipt.StockItemIds.Count -eq 3) 'Delivered, cancelled and outstanding units retain their individual product identity'
Check ($store.modData[$savedKey] -notmatch 'BooksDelivered|BooksUnlocked' -and $store.modData[$savedKey] -match 'IndependentField') 'Only retired guide milestones disappear'
$before = $store.modData[$savedKey]
$migrateReceipt.Invoke($null,@())
Check ($before -ceq $store.modData[$savedKey]) 'Repeating receipt migration never changes a canonical record'
$store.modData[$savedKey]=($before | ConvertFrom-Json -AsHashtable | ForEach-Object {
    $_.CertificationGuideDelivered=$true; $_.StockDay=-1; $_.StockVisit=-1; $_.StockTier=0
    $_.StockItemIds=@(); $_.StockOfferedIds=@(); $_.Remove('StockCancelledIds'); $_
} | ConvertTo-Json -Depth 8)
