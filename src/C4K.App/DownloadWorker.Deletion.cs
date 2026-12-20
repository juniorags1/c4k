using System.Text.Json;
using System.Security.Cryptography;
using System.Text;

namespace C4K;

public sealed record DeletePreview(string Token, string[] Items, string[] Files, string[] ExternalTasks, string[] Blockers);
public sealed partial class DownloadWorker
{
    private DateTimeOffset nextCleanupMetadata;
    private async Task RefreshCleanupSeasons(CancellationToken ct)
    {
        if (nextCleanupMetadata > DateTimeOffset.UtcNow) return;
        nextCleanupMetadata=DateTimeOffset.UtcNow.AddHours(1);
        foreach(var series in repository.CleanupSeries())
        {
            try
            {
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(8));
                using var response=await sourceHttp.GetAsync($"https://v3-cinemeta.strem.io/meta/series/{series}.json",timeout.Token);
                response.EnsureSuccessStatusCode();using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
                repository.ApplySeasonMetadata(series,json.RootElement,DateTimeOffset.UtcNow);
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
            catch { /* Unknown season boundaries never authorize deletion. Retry in an hour. */ }
        }
    }
    private List<MediaItem> DeleteItems(string id,bool season)
    {
        var all=repository.Media();var item=all.FirstOrDefault(m=>m.Id==id);
        if(item is null)return [];
        return season && item.Type=="series" ? all.Where(m=>m.Type=="series" && m.MetaId==item.MetaId &&
            string.Join(':',m.VideoId.Split(':').Take(2))==string.Join(':',item.VideoId.Split(':').Take(2))).ToList() : [item];
    }
    public async Task<DeletePreview?> PreviewDelete(string id,bool season,CancellationToken ct)
    {
        await Gate.WaitAsync(ct);try
        {
            var items=DeleteItems(id,season);if(items.Count==0)return null;
            using var qbit=Client();await qbit.Connect(settings.Current.Username,settings.Password,ct);
            return (await InspectDelete(items,qbit,ct)).Preview;
        } finally{Gate.Release();}
    }
    public async Task<bool> Delete(string id,CancellationToken ct,bool season=false,string? token=null,bool confirmExternal=false)
    {
        await Gate.WaitAsync(ct);try
        {
            var items=DeleteItems(id,season);if(items.Count==0)return false;
            await DeleteGroup(items,confirmExternal,token,false,ct);return true;
        }finally{Gate.Release();}
    }
    private async Task<(DeletePreview Preview,List<string> Hashes)> InspectDelete(List<MediaItem> items,QbitClient qbit,CancellationToken ct)
    {
        var blockers=new List<string>();var external=new List<string>();var hashes=new List<string>();
        var paths=items.Select(m=>Path.GetFullPath(Path.Combine(files.Root,m.FileName))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var item in items)
        {
            var path=Path.GetFullPath(Path.Combine(files.Root,item.FileName));
            if(!path.StartsWith(Path.TrimEndingDirectorySeparator(files.Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) blockers.Add("Caminho fora da biblioteca: "+item.VideoId);
            else if(File.Exists(path) && files.Resolve(item.FileName) is null) blockers.Add("Arquivo indisponível: "+item.VideoId);
            foreach(var other in repository.Media().Where(m=>!items.Any(i=>i.Id==m.Id) && string.Equals(m.FileName,item.FileName,StringComparison.OrdinalIgnoreCase)))
                blockers.Add("Arquivo compartilhado: "+other.VideoId);
        }
        var torrents=await qbit.Get("torrents/info",ct);
        foreach(var torrent in torrents.EnumerateArray())
        {
            var hash=torrent.GetProperty("hash").GetString()!;var save=torrent.GetProperty("save_path").GetString()!;
            var entries=await qbit.Get("torrents/files?hash="+hash,ct);
            if(!entries.EnumerateArray().Any(f=>paths.Contains(Path.GetFullPath(Path.Combine(save,f.GetProperty("name").GetString()!)))))continue;
            hashes.Add(hash);
            var managed=torrent.GetProperty("tags").GetString()!.Split(',').Any(t=>t.Trim()=="C4K");
            foreach(var job in repository.Downloads().Where(j=>string.Equals(j.Hash,hash,StringComparison.OrdinalIgnoreCase) && j.State is not ("Removed" or "Cancelled") && !items.Any(i=>i.VideoId==j.Request.VideoId && i.Type==j.Request.Type)))
                blockers.Add("Outro item usa o mesmo torrent: "+job.Request.VideoId);
            foreach(var other in repository.Media().Where(m=>!items.Any(i=>i.Id==m.Id)))
                if(entries.EnumerateArray().Any(f=>string.Equals(Path.GetFullPath(Path.Combine(save,f.GetProperty("name").GetString()!)),Path.GetFullPath(Path.Combine(files.Root,other.FileName)),StringComparison.OrdinalIgnoreCase)))
                    blockers.Add("Outro item usa o mesmo torrent: "+other.VideoId);
            if(!managed)external.Add((torrent.TryGetProperty("name",out var name)?name.GetString():hash)+" ["+hash+"] — tarefa será removida mantendo todos os demais arquivos: "+string.Join(", ",entries.EnumerateArray().Select(f=>f.GetProperty("name").GetString())));

        }
        var names=items.Select(i=>i.Title+" · "+i.VideoId).Order().ToArray();
        var fileNames=items.Select(i=>i.FileName).Order().ToArray();
        var signature=JsonSerializer.Serialize(new {names,fileNames,external=external.Order(),hashes=hashes.Order(),blockers=blockers.Distinct().Order(),
            stamps=items.Select(i=>{var p=Path.Combine(files.Root,i.FileName);return File.Exists(p)?new FileInfo(p).Length+":"+File.GetLastWriteTimeUtc(p).Ticks:"missing";})});
        return(new(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(signature))),names,fileNames,external.ToArray(),blockers.Distinct().ToArray()),hashes);
    }
    private async Task DeleteGroup(List<MediaItem> items,bool confirmExternal,string? token,bool automatic,CancellationToken ct)
    {
        using var qbit=Client();await qbit.Connect(settings.Current.Username,settings.Password,ct);
        var inspection=await InspectDelete(items,qbit,ct);var preview=inspection.Preview;
        if(preview.Blockers.Length>0)throw new InvalidOperationException(string.Join("; ",preview.Blockers));
        if(token is not null && token!=preview.Token)throw new InvalidOperationException("A seleção mudou. Confira a prévia novamente.");
        if(preview.ExternalTasks.Length>0 && (automatic || !confirmExternal || token is null))
            throw new InvalidOperationException("Confirme na prévia a remoção da tarefa externa, mantendo os demais arquivos.");
        var handles=new List<FileStream>();
        var restore=new HashSet<string>();
        var torrentStates=await qbit.Get("torrents/info",ct);
        foreach(var torrent in torrentStates.EnumerateArray())
        {
            var hash=torrent.GetProperty("hash").GetString()!;
            if(inspection.Hashes.Contains(hash) && torrent.TryGetProperty("state",out var state) &&
                state.GetString() is {} value && !value.StartsWith("stopped",StringComparison.OrdinalIgnoreCase) && !value.StartsWith("paused",StringComparison.OrdinalIgnoreCase)) restore.Add(hash);
        }
        try
        {
            // Stopping is reversible and releases qBittorrent's own file handles.
            // Validate every local file before removing any torrent or physical file.
            foreach(var hash in inspection.Hashes)await qbit.Post("torrents/stop",new(){["hashes"]=hash},ct);
            foreach(var file in items.Select(i=>i.FileName).Distinct(StringComparer.OrdinalIgnoreCase))
                if(files.Resolve(file) is {} path)
                {
                    for(var attempt=0;;attempt++)
                    {
                        try { handles.Add(new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.Delete));break; }
                        catch(IOException) when(attempt<4){await Task.Delay(200,ct);}
                    }
                }
            foreach(var hash in inspection.Hashes)
            {
                await qbit.Post("torrents/delete",new(){["hashes"]=hash,["deleteFiles"]="false"},ct);restore.Remove(hash);
            }
            foreach(var item in items)
            {
                var subtitle=repository.Subtitle(item.Id);
                if(subtitle is not null && !repository.Media().Any(m=>!items.Any(i=>i.Id==m.Id) && repository.Subtitle(m.Id)?.FileName==subtitle.FileName) && files.ResolveSubtitle(subtitle.FileName) is {} sub)File.Delete(sub);
                if(files.Resolve(item.FileName) is {} path)File.Delete(path);
                repository.RemoveMedia(item.Id);
                foreach(var job in repository.Downloads().Where(j=>j.Request.VideoId==item.VideoId && j.Request.Type==item.Type))repository.SaveDownload(job with{State="Removed",Error=null});
                repository.CleanupResult(item.VideoId,DateTimeOffset.UtcNow,null);
            }
        }finally
        {
            foreach(var handle in handles)handle.Dispose();
            foreach(var hash in restore)
                try { using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));await qbit.Post("torrents/start",new(){["hashes"]=hash},timeout.Token); }
                catch { /* Keep the original deletion failure; a stopped torrent can be resumed manually. */ }
        }
    }
}
