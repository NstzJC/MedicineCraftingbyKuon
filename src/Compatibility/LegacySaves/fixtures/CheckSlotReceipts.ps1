# ItemHarness retains the native serializer and directs Unity's scene-side warning sink to stdout.
$player=[PlayerStore]::Instance
$previousData=$player.modData
$previousSales=$player.soldItemsTracker
$logField=$entry.GetType().GetField('log',$static)
$previousLog=$logField.GetValue($null)
try {
    $logField.SetValue($null,[ModLog]::new($package.Manifest))
    $player.modData=[Collections.Generic.Dictionary[string,string]]::new()
    $player.soldItemsTracker=[Collections.Generic.List[SoldItem]]::new()
    $prefix='MedicineCraftingbyKuon:'
    $key=$prefix+'supplier_receipts_v1'
    $old=$prefix+'chemist_progress_2026_11_06'
    $saveType=$mod.GetType('MedicineCraftingbyKuon.SupplySave')
    $readReceipt=$saveType.GetMethod('Read',$static)
    $receipt=$readReceipt.Invoke($null,@())
    $receipt.CertificationGuideDelivered=$true
    $receipt.StockDay=5; $receipt.StockVisit=3; $receipt.StockTier=4
    $receipt.StockItemIds.Add('black_injector'); $receipt.StockItemIds.Add('black_injector')
    $receipt.StockOfferedIds.Add('black_injector')
    $receipt.CertifierSale.Day=5; $receipt.CertifierSale.Offer=$true; $receipt.CertifierSale.Placed=$true
    $saveType.GetMethod('Save',$static).Invoke($null,@($receipt))
    $before=$player.modData[$key]
    $broken='{"StockDay":5,"StockItemIds":null}'
    $player.modData[$old]=$broken
    $release=$mod.GetType('MedicineCraftingbyKuon.LegacySupplierReceipts').GetMethod('Restore',$static)
    $release.Invoke($null,@())
    $paused=$readReceipt.Invoke($null,@())
    Check ($player.modData.ContainsValue($broken) -and $player.modData.ContainsValue($before) -and
        $paused.StockOfferedIds.Count -eq 1 -and $paused.StockItemIds.Count -eq 2 -and $paused.CertifierSale.Placed -and
        $paused.CertifierSale.DeferredDay -eq -1 -and $paused.CertificationGuideDelivered -and $paused.DeferredStockVisit -ge 0) 'Partial historical stock retains both raw records, all verifiable units and independent doctor operations'
    $player.modData[$key]='{}'
    $empty=$readReceipt.Invoke($null,@())
    Check ($player.modData.ContainsValue('{}') -and $empty.GuideDeliveryUnverified -and $empty.DeferredStockVisit -ge 0) 'A malformed canonical receipt survives recovery without a duplicate first guide'

    $black=Item 'black_injector'; $black.uniqueId=8201; $black.SetGameItemType('NARCOTIC')
    CallItemAdapter 'Set' @($black,'PE_PHARMA_ORIGIN_V2','original')
    CallItemAdapter 'Set' @($black,'PE_PHARMA_CERTIFIED','old label')
    $player.modData[$old]=$before
    $valid=$prefix+'certificate_refund_v2_701'
    $oldSale=[SoldItem]::new(); $oldSale.itemId='black_injector'; $oldSale.itemUniqueId=701; $oldSale.soldPrice=171
    $player.modData[$valid]=[Newtonsoft.Json.JsonConvert]::SerializeObject($oldSale)
    $player.modData[$valid]='{"Sale":'+$player.modData[$valid]+',"Units":3,"Reputation":-1,"Lines":["legacy"]}'
    $invalid=$prefix+'certificate_refund_v2_702'
    $player.modData[$invalid]=$player.modData[$valid]
    $player.modData['other:certificate_refund_v2_701']='untouched'
    $slot=$mod.GetType('MedicineCraftingbyKuon.SessionItems').GetMethod('MigrateLegacySlot',$static)
    $inputs=[object[]]::new(2); $inputs[1]=[GameItem[]]@($black)
    $slot.Invoke($null,$inputs)
    Check (!$player.modData.ContainsKey($valid) -and $player.modData.ContainsKey($invalid) -and
        $player.modData['other:certificate_refund_v2_701'] -ceq 'untouched' -and !$black.IsGameItemType('NARCOTIC')) 'Only a verifiable claim and a proven first historical black restriction retire'
    $black.SetGameItemType('NARCOTIC')
    $slot.Invoke($null,$inputs)
    Check ($black.IsTag('NARCOTIC') -and $black.IsGameItemType('NARCOTIC')) 'A restriction added by another mod after that migration is retained on reload'

    $good=Released-Injector; $good.uniqueId=8202
    $damaged=Released-Injector; $damaged.uniqueId=8203
    CallItemAdapter 'Set' @($damaged,'PE_PHARMA_ORIGIN_V2','unknown source')
    $sameA=Released-Injector; $sameA.uniqueId=8204
    $sameB=Released-Injector; $sameB.uniqueId=8204
    foreach($uid in 8202,8203,8204,8299){
        $row=[SoldItem]::new(); $row.itemUniqueId=$uid; $row.itemId='PE_immunivax'; $row.soldPrice=147
        $player.soldItemsTracker.Add($row)
    }
    $inputs[1]=[GameItem[]]@($good,$damaged,$sameA,$sameB)
    $slot.Invoke($null,$inputs)
    foreach($physical in $inputs[1]){ $lateMedicine.Invoke($null,@($physical)) }
    Check ($good.identifier -ceq 'large_purple_injector' -and $player.soldItemsTracker[0].itemId -ceq $good.identifier -and
        $damaged.identifier -ceq 'PE_immunivax' -and $player.soldItemsTracker[1].itemId -ceq $damaged.identifier -and
        $sameA.identifier -ceq 'PE_immunivax' -and $sameB.identifier -ceq 'PE_immunivax' -and $player.soldItemsTracker[2].itemId -ceq 'PE_immunivax' -and
        $player.soldItemsTracker[3].itemId -ceq 'PE_immunivax') 'Unique healthy sales migrate independently of an unreadable sibling and duplicate UID; ambiguous unlinked stock stays intact'
    $inputs[1]=[GameItem[]]@()
    $types=$fixtureDirectories[$fixtureDirectories.Count-1].factoryDictionary
    $originalFactory=$types['PE_immunivax']
    try {
        $types['PE_immunivax']=[Func[GameItem]]{Item 'outside'}
        $slot.Invoke($null,$inputs)
        Check ($player.soldItemsTracker[3].itemId -ceq 'PE_immunivax') 'A directory takeover after registration prevents orphan sale normalization'
    } finally { $types['PE_immunivax']=$originalFactory }
    $slot.Invoke($null,$inputs)
    Check ($player.soldItemsTracker[3].itemId -ceq 'large_purple_injector' -and $player.soldItemsTracker[3].soldPrice -eq 147) 'An orphan sale with a proven SKU normalizes without inventing a physical item'
} finally {
    $logField.SetValue($null,$previousLog)
    $player.modData=$previousData
    $player.soldItemsTracker=$previousSales
}
