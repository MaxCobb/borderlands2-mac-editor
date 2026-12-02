using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Borderlands2.Application;

namespace Borderlands2.Mac;
public sealed partial class MainWindow : Window
{
    private readonly EditSession session;
    private bool transition;
    public bool AllowShutdown {get;private set;}
    private static FilePickerFileType SaveType=>new("角色存档"){Patterns=new[]{"*.sav"}};
    public MainWindow() : this(new EditSession(new EditorBackend(),new LocalDiagnosticLog(),Borderlands2.Infrastructure.LocalEquipmentCatalog.LoadDefault())) { }
    public MainWindow(EditSession session)
    {
        this.session=session;AvaloniaXamlLoader.Load(this);DataContext=session;
        Closing+=(_,e)=>{if(!AllowShutdown){e.Cancel=true;_=RequestQuitAsync();}};
        KeyDown+=async(_,e)=>
        {
            if((e.KeyModifiers&(KeyModifiers.Meta|KeyModifiers.Control))==0)return;
            if(e.Key==Key.O){e.Handled=true;await OpenAsync();}
            else if(e.Key==Key.Z){e.Handled=true;if((e.KeyModifiers&KeyModifiers.Shift)!=0)session.Redo();else session.Undo();}
            else if(e.Key==Key.S){e.Handled=true;await SaveAsync();}
        };
    }

    private async Task<IStorageFolder?> TryGetDefaultSaveFolderAsync(bool preferSourceDirectory)
    {
        try
        {
            if(preferSourceDirectory&&!string.IsNullOrEmpty(session.SourcePath))
            {
                string? sourceDir=Path.GetDirectoryName(session.SourcePath);
                if(!string.IsNullOrEmpty(sourceDir)&&Directory.Exists(sourceDir))
                    return await StorageProvider.TryGetFolderFromPathAsync(sourceDir);
            }
            string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string saveRoot=Path.Combine(home,"Library","Application Support","Borderlands 2","WillowGame","SaveData");
            if(!Directory.Exists(saveRoot))return null;
            var accounts=Directory.GetDirectories(saveRoot)
                .Where(d=>!Path.GetFileName(d).StartsWith('.'))
                .OrderByDescending(Directory.GetLastWriteTimeUtc)
                .ToArray();
            string target=accounts.Length>0?accounts[0]:saveRoot;
            return await StorageProvider.TryGetFolderFromPathAsync(target);
        }
        catch{return null;}
    }

    private async Task ManageAsync(string action)
    {
        if(transition||session.IsBusy)return;transition=true;
        try
        {
            var preview=await session.CreateInventoryOperationAsync(action);if(preview==null)return;
            if(await ConfirmAsync(preview.Title,preview.Description+"\n\n确认后加入工作副本，支持撤销；请保存。","确认修改"))session.AcceptInventoryOperation(preview);
        }
        catch(Exception e){session.ReportExternalError(e);}
        finally{transition=false;}
    }
    private async Task ApplyProgressionAsync(Func<Task<ProgressionPreview?>> factory)
    {
        if(transition||session.IsBusy)return;transition=true;
        try
        {
            var preview=await factory();if(preview==null)return;
            if(await ConfirmAsync(preview.Title,preview.Description+"\n\n确认后加入工作副本，支持撤销；请保存。","确认修改"))session.AcceptProgressionPreview(preview);
        }
        catch(Exception e){session.ReportExternalError(e);}
        finally{transition=false;}
    }
    private async void CapacitySave_Click(object? sender,RoutedEventArgs e)=>await ApplyProgressionAsync(()=>session.CreateCapacityPreviewAsync());
    private async void MaxBlackMarket_Click(object? sender,RoutedEventArgs e)=>await ApplyProgressionAsync(()=>session.CreateCapacityPreviewAsync(maxAmmoSdu:true,maxPreset:true));
    private async void PlaythroughSave_Click(object? sender,RoutedEventArgs e)=>await ApplyProgressionAsync(()=>session.CreatePlaythroughPreviewAsync());
    private async void UnlockFastTravel_Click(object? sender,RoutedEventArgs e)=>await ApplyProgressionAsync(()=>session.CreateUnlockFastTravelPreviewAsync());
    private async void ManageDuplicate_Click(object? sender,RoutedEventArgs e)=>await ManageAsync("duplicate");
    private async void ManageDelete_Click(object? sender,RoutedEventArgs e)=>await ManageAsync("delete");
    private async void ManageMove_Click(object? sender,RoutedEventArgs e)=>await ManageAsync("move");
    private async void ManageMetadata_Click(object? sender,RoutedEventArgs e)=>await ManageAsync("metadata");
    private async void SyncAll_Click(object? sender,RoutedEventArgs e)=>await ManageAsync("sync-all");
    private async void SyncEquipped_Click(object? sender,RoutedEventArgs e)=>await ManageAsync("sync-equipped");
    private void UseCharacterLevel_Click(object? sender,RoutedEventArgs e)=>session.UseCharacterBatchLevel();
    private void ChooseCreationAsset_Click(object? sender,RoutedEventArgs e)=>session.ChooseCreationAsset();
    private void GenerateCreation_Click(object? sender,RoutedEventArgs e)=>session.GenerateCreationCode();
    private async void GenerateAndImportCreation_Click(object? sender,RoutedEventArgs e)
    {
        session.GenerateCreationCode();
        if(session.CanPreviewImport)await ImportCodeAsync();
    }
    private void ShowCode_Click(object? sender,RoutedEventArgs e)=>session.NavigationIndex=3;
    private void Undo_Click(object? sender,RoutedEventArgs e)=>session.Undo();
    private void Redo_Click(object? sender,RoutedEventArgs e)=>session.Redo();
    private async void Open_Click(object? sender,RoutedEventArgs e)=>await OpenAsync();
    private async void Save_Click(object? sender,RoutedEventArgs e)=>await SaveAsync();
    private async void Preview_Click(object? sender,RoutedEventArgs e)=>await session.PreviewAsync();
    private async void Reset_Click(object? sender,RoutedEventArgs e)
    {
        if(transition||session.IsBusy)return;
        transition=true;
        try{if(!session.HasUnsavedChanges||await ConfirmAsync("恢复原值？","将放弃当前未保存修改，恢复最近打开或保存的状态；可撤销此恢复。","恢复原值"))session.Reset();}
        finally{transition=false;}
    }
    private async Task OpenAsync()
    {
        if(transition||session.IsBusy)return;transition=true;
        try
        {
            if(session.HasUnsavedChanges&&!await ConfirmAsync("打开另一个存档？","当前有未保存修改。继续打开会放弃这些修改。","放弃并打开"))return;
            var start=await TryGetDefaultSaveFolderAsync(preferSourceDirectory:true);
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="打开角色存档副本",AllowMultiple=false,SuggestedStartLocation=start,FileTypeFilter=new[]{SaveType,FilePickerFileTypes.All}});
            if(files.Count==0)return;
            string? path=files[0].TryGetLocalPath();if(path==null){session.Notify("请选择已下载到本机的文件。");return;}
            await session.OpenAsync(path,discardConfirmed:true);
        }
        catch(Exception error){session.ReportExternalError(error);}
        finally{transition=false;}
    }
    private async Task SaveAsync()
    {
        if(transition||!session.CanSave)return;transition=true;
        try
        {
            var start=await TryGetDefaultSaveFolderAsync(preferSourceDirectory:true);
            var file=await StorageProvider.SaveFilePickerAsync(new(){Title="另存为新的角色副本",SuggestedStartLocation=start,SuggestedFileName=Path.GetFileNameWithoutExtension(session.SourcePath)+"-edited",DefaultExtension="sav",FileTypeChoices=new[]{SaveType},ShowOverwritePrompt=false});
            if(file==null)return;
            string? path=file.TryGetLocalPath();if(path==null){session.Notify("请选择本机目录。");return;}
            await session.SaveAsync(path);
        }
        catch(Exception error){session.ReportExternalError(error);}
        finally{transition=false;}
    }
    private async void OverwriteSave_Click(object? sender,RoutedEventArgs e)
    {
        if(transition||!session.CanSave)return;transition=true;
        try
        {
            string message=$"请先退出游戏，避免游戏保存或云同步冲突。\n\n目标文件：{session.SourcePath}\n\n覆盖前会在同目录自动生成带时间戳的 .bak 备份并校验原文件字节；校验通过后再安全替换当前存档。";
            if(!await ConfirmAsync("自动备份并覆盖原存档？",message,"备份并覆盖"))return;
            await session.SaveOverwriteWithBackupAsync();
        }
        catch(Exception error){session.ReportExternalError(error);}
        finally{transition=false;}
    }
    private async void NewCharacter_Click(object? sender,RoutedEventArgs e)
    {
        if(transition||!session.CanSave)return;transition=true;
        try
        {
            var start=await TryGetDefaultSaveFolderAsync(preferSourceDirectory:false);
            var folders=await StorageProvider.OpenFolderPickerAsync(new(){Title="选择游戏的 SaveData 账号目录",AllowMultiple=false,SuggestedStartLocation=start});
            if(folders.Count==0)return;
            string? directory=folders[0].TryGetLocalPath();
            if(directory==null){session.Notify("请选择本机游戏存档目录。");return;}
            var slot=await Task.Run(()=>NewCharacterSlot.Find(directory,new EditorBackend()));
            if(!await ConfirmAsync("保存为新的游戏人物？",$"请先退出游戏，避免游戏保存或云同步冲突。\n\n将创建独立人物，内部编号：{slot.Id}\n目标：{slot.Path}\n\n原人物保留。保存后重新启动游戏查看人物列表。","保存新人物"))return;
            // Re-scan after confirmation; never silently use a different slot.
            var current=await Task.Run(()=>NewCharacterSlot.Find(directory,new EditorBackend()));
            if(current!=slot){session.Notify("目录内容已变化，请重新选择保存为新人物。");return;}
            await session.SaveAsync(slot.Path,slot.Id);
        }
        catch(Exception error){session.ReportExternalError(error);}
        finally{transition=false;}
    }
    private async void ImportCode_Click(object? sender,RoutedEventArgs e)=>await ImportCodeAsync();
    private async Task ImportCodeAsync()
    {
        if(transition||!session.CanPreviewImport)return;transition=true;
        try
        {
            if(session.CodePreview.IsBatch)
            {
                var batch=await session.CreateBatchImportPreviewAsync();if(batch==null)return;
                string sample=string.Join("\n",batch.Names.Take(6).Select(n=>"• "+n))+(batch.Names.Count>6?$"\n…等共 {batch.Names.Count} 件":"");
                string message=$"角色来源：{Path.GetFileName(batch.SourcePath)}\n目标：{batch.TargetLocation}\n待导入：{batch.ImportedCount} 件\n{sample}\n\n目标占用：{batch.Before} → {batch.After} / {batch.Capacity}\n\n确认后将全部加入工作副本（支持单步撤销），之后仍需保存。";
                if(await ConfirmAsync($"批量导入 {batch.ImportedCount} 件装备？",message,"确认批量导入"))session.AcceptBatchImportPreview(batch);
                return;
            }
            var preview=await session.CreateImportPreviewAsync();if(preview==null)return;
            var plan=preview.Plan;
            string singleMsg=$"角色来源：{Path.GetFileName(preview.SourcePath)}\n目标：{session.ImportDestination}\n装备：{plan.Name}（{plan.Kind}）\n数量：1，未装备，普通标记\n目标占用：{plan.Before} → {plan.After} / {plan.Capacity}\n\n确认仅加入修改预览，之后仍需保存。不会覆盖原装备或原存档。";
            if(await ConfirmAsync("将这件装备加入修改预览？",singleMsg,"加入修改预览"))session.AcceptImportPreview(preview);
        }
        catch(Exception error){session.ReportExternalError(error);}
        finally{transition=false;}
    }
    private async void EquipmentAsset_Click(object? sender,RoutedEventArgs e)
    {
        if(transition||!session.CanPreviewAsset)return;transition=true;
        try
        {
            var preview=await session.CreateAssetPreviewAsync();if(preview==null)return;
            string prefixNote=preview.SyncedNewPrefix!=null?$"\n自动同步前缀：{preview.SyncedOldPrefix?.FriendlyChoiceLabel} → {preview.SyncedNewPrefix.FriendlyChoiceLabel}":"";
            if(await ConfirmAsync("修改这件装备的资源？",$"{preview.Location}装备 #{preview.Index} / {preview.Old.Field}\n原值：{preview.Old.FriendlyChoiceLabel}\n新值：{preview.Replacement.FriendlyChoiceLabel}{prefixNote}\n\n整枪制造商与具体部件是不同字段。编号、等级及其他装备不变；资源可编码不代表搭配兼容。确认后累积到工作副本，仍需保存。","加入修改预览"))session.AcceptAssetPreview(preview);
        }
        catch(Exception error){session.ReportExternalError(error);}
        finally{transition=false;}
    }
    private async void EquipmentLevel_Click(object? sender,RoutedEventArgs e)
    {
        if(transition||!session.CanEditEquipmentLevel)return;transition=true;
        try
        {
            var preview=await session.CreateEquipmentLevelPreviewAsync();if(preview==null)return;
            if(await ConfirmAsync("修改这件装备的等级？",$"仅修改选中{preview.Location}装备 #{preview.Index}\n等级：{preview.OldGrade} → {preview.Grade}\n阶段：{preview.OldStage} → {preview.Stage}\n\n编号、部件及其他装备不变。确认后与其他已确认操作累积。编码范围不保证游戏可用；确认后仍需保存。","加入修改预览"))session.AcceptEquipmentLevelPreview(preview);
        }
        catch(Exception error){session.ReportExternalError(error);}
        finally{transition=false;}
    }
    private async void DuplicateWeapon_Click(object? sender,RoutedEventArgs e)
    {
        if(transition||!session.CanDuplicateWeapon)return;transition=true;
        try
        {
            var preview=await session.CreateDuplicateWeaponPreviewAsync();if(preview==null)return;
            var plan=preview.Plan;
            string message=$"来源：{Path.GetFileName(preview.SourcePath)} / 背包武器 #{preview.DuplicateWeaponIndex}\n武器：{plan.Name}\n\n原武器保留；副本使用独立编号、未装备、普通标记。\n目标占用：{plan.Before} → {plan.After} / {plan.Capacity}\n\n确认后累积到工作副本，可继续编辑、撤销或保存。";
            if(await ConfirmAsync("复制选中的武器？",message,"复制到修改预览"))session.AcceptImportPreview(preview);
        }
        catch(Exception error){session.ReportExternalError(error);}
        finally{transition=false;}
    }
    private void CheckCode_Click(object? sender,RoutedEventArgs e)=>session.CodePreview.Check();
    private void ClearCode_Click(object? sender,RoutedEventArgs e)=>session.CodePreview.Clear();
    private async void CopyCode_Click(object? sender,RoutedEventArgs e)
    {
        if(!session.CanCopyInventoryCode)return;
        try
        {
            if(Clipboard==null){session.Notify("剪贴板不可用，可选中代码手动复制。");return;}
            await Clipboard.SetTextAsync(session.InventoryCode);session.Notify("已复制装备代码，存档未改变。");
        }
        catch(Exception error){session.ReportExternalError(error);}
    }
    public async Task RequestQuitAsync()
    {
        if(transition)return;
        if(session.IsBusy){session.Notify("请等待当前操作完成后再退出。");return;}
        transition=true;
        try
        {
            if(session.HasUnsavedChanges&&!await ConfirmAsync("退出存档编辑器？","当前有未保存修改。退出会放弃这些修改。","放弃并退出"))return;
            AllowShutdown=true;Close();
        }
        finally{transition=false;}
    }
    private async Task<bool> ConfirmAsync(string title,string message,string action)
    {
        var dialog=new Window{Title=title,CanResize=false,SizeToContent=SizeToContent.WidthAndHeight,WindowStartupLocation=WindowStartupLocation.CenterOwner,MinWidth=380,MaxWidth=480};
        var cancel=new Button{Content="继续编辑",IsDefault=true,MinWidth=100};
        var confirm=new Button{Content=action,MinWidth=110};
        cancel.Click+=(_,_)=>dialog.Close(false);confirm.Click+=(_,_)=>dialog.Close(true);
        dialog.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)dialog.Close(false);};
        dialog.Content=new StackPanel{Margin=new Thickness(24),Spacing=22,Children={new TextBlock{Text=message,TextWrapping=Avalonia.Media.TextWrapping.Wrap,MaxWidth=400},new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=10,Children={cancel,confirm}}}};
        return await dialog.ShowDialog<bool>(this);
    }
}
