using C4K;
using Microsoft.Data.Sqlite;
using System.Text.Json;
using System.Net;

var directory = Path.Combine(Path.GetTempPath(), "c4k-recovery-" + Guid.NewGuid().ToString("N"));
var root = Path.Combine(directory, "media");
Directory.CreateDirectory(root);
var checks = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new Exception("FAIL: " + description);
    checks++;
}

MobileAccessChecks.Run(directory, Check);
// Banco no formato da versão 0.1: garante migração aditiva de uma instalação existente.
using (var old = new SqliteConnection($"Data Source={Path.Combine(directory, "c4k.db")}"))
{
    old.Open(); using var command = old.CreateCommand();
    command.CommandText = """
        CREATE TABLE media(id TEXT PRIMARY KEY,type TEXT NOT NULL,meta_id TEXT NOT NULL,video_id TEXT NOT NULL UNIQUE,
        title TEXT NOT NULL,file_name TEXT NOT NULL,season INTEGER,episode INTEGER);
        INSERT INTO media VALUES ('legacy','movie','c4k:legacy','c4k:legacy','Biblioteca anterior','legacy.mp4',NULL,NULL);
        """;
    command.ExecuteNonQuery();
}
var repository = new Repository(directory);
Check(repository.Media().Single().Id == "legacy", "Migração preserva o registro anterior");
var source = Path.Combine(directory, "source.mp4");
var bytes = Enumerable.Range(0, 4096).Select(n => (byte)(n % 251)).ToArray();
await File.WriteAllBytesAsync(source, bytes);
var request = new ImportRequest(new RegisterMedia("movie", "c4k:recovery", "c4k:recovery", "Recuperação", "pending.mp4", null, null), source, null, null, ForceCopy: true);
var job = repository.QueueImport(request);
repository.ImportState(job.Id, "Importing", 17, "Copy");
var partial = Path.Combine(root, job.Id + ".mp4.partial");
await File.WriteAllBytesAsync(partial, bytes[..17]);
Check(repository.Media().Count == 1, "Arquivo interrompido não está publicado");

// Novo repositório/worker, simulando retorno após encerramento do processo anterior.
var restarted = new Repository(directory);
using var worker = new ImportWorker(restarted, new MediaFiles(root));
await worker.StartAsync(CancellationToken.None);
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
while (restarted.Imports(job.Id).Single().State is not ("Ready" or "Failed"))
    await Task.Delay(50, timeout.Token);
await worker.StopAsync(CancellationToken.None);
var finished = restarted.Imports(job.Id).Single();
Check(finished.State == "Ready" && finished.Method == "Copy", "Worker recupera importação interrompida");
var item = restarted.Media().Single(m => m.VideoId == "c4k:recovery");
var destination = Path.Combine(root, item.FileName);
Check((await File.ReadAllBytesAsync(destination)).SequenceEqual(bytes), "Publicação contém todos os bytes");
Check(!File.Exists(partial), "Parcial interrompido foi substituído");
Check((await File.ReadAllBytesAsync(source)).SequenceEqual(bytes), "Fonte foi preservada na recuperação");
await File.WriteAllBytesAsync(source, [7, 8, 9]);
Check((await File.ReadAllBytesAsync(destination)).SequenceEqual(bytes), "Cópia independente não muda com o original");
var automationDirectory = Path.Combine(directory, "automation"); Directory.CreateDirectory(automationDirectory);
var automation = new AutomationSettings(automationDirectory);
automation.Save(new(true, "https://torrentio.strem.fun/manifest.json", "http://127.0.0.1:8082", "admin", "fixture-secret"));
Check(automation.Password == "fixture-secret" && !File.ReadAllText(Path.Combine(automationDirectory, "automation.json")).Contains("fixture-secret"), "Senha protegida com DPAPI");
Check(!JsonSerializer.Serialize(automation.Public()).Contains("fixture-secret"), "Status não revela senha");
var customNew = Path.Combine(directory, "custom-new");
automation.Save(new(false, automation.Current.Provider, automation.Current.QbitUrl, "admin", null, customNew));
Check(new AutomationSettings(automationDirectory).Current.NewDirectory == customNew && automation.Password == "fixture-secret", "Pasta de incompletos persiste sem perder credenciais");
automation.Save(new(false, automation.Current.Provider, automation.Current.QbitUrl, "admin", null));
Check(automation.Current.NewDirectory == customNew, "Cliente antigo preserva pasta personalizada");
foreach (var invalid in new[] { "", "relative", @"\\server\media", Path.GetPathRoot(directory)! })
{
    var rejected = false;
    try { automation.Save(new(false, automation.Current.Provider, automation.Current.QbitUrl, "admin", null, invalid)); }
    catch (ArgumentException) { rejected = true; }
    Check(rejected && automation.Current.NewDirectory == customNew, "Pasta inválida recusada sem alterar configuração");
}
var cancelDir = Path.Combine(directory, "cancel-failed"); Directory.CreateDirectory(cancelDir);
var cancelRepo = new Repository(cancelDir);
var cancelJob = cancelRepo.QueueDownload(new("movie", "tt1234567"));
Check(!cancelRepo.CancelFailedDownload(cancelJob.Id) && !cancelRepo.CancelFailedDownload("unknown"), "Cancelar rejeita tarefa ativa e inexistente");
cancelRepo.SaveDownload(cancelJob with { State = "Failed", Hash = "fixture-hash", Error = "Fixture" });
Check(cancelRepo.CancelFailedDownload(cancelJob.Id) && cancelRepo.CancelFailedDownload(cancelJob.Id), "Cancelar falha é idempotente");
Check(new Repository(cancelDir).Downloads().Single() is { State:"Cancelled", Hash:"fixture-hash", Error:null }, "Cancelamento persiste após reinício e mantém referência do torrent");
cancelRepo.Record("library", "movie", "tt1234567", "libraryAdd", null, null, null, true);
Check(cancelRepo.Downloads().Single().State == "Cancelled", "Evento automático não reativa cancelado");
Check(cancelRepo.QueueDownload(new("movie", "tt1234567")).State == "Queued", "Pedido manual explícito permite solicitar novamente");
var downloads = new Repository(automationDirectory);
downloads.Record("library", "series", "tt1234567", "libraryAdd", null, null, null, true);
downloads.Record("library", "series", "tt1234567", "libraryAdd", null, null, null, true);
Check(downloads.WatchedPlans().Single().FromBeginning && downloads.Downloads().Count==0, "LibraryAdd persiste e deduplica intenção dos primeiros episódios");
Check(new Repository(automationDirectory).WatchedPlans().Single().FromBeginning, "Intenção inicial sobrevive reinício");
var hash = new string('a', 40);
using var result = JsonDocument.Parse(JsonSerializer.Serialize(new { streams = new[] {
    new { name="Torrentio\n1080p", title="👤 9999", infoHash=new string('b',40), fileIdx=0 },
    new { name="Torrentio\n4k", title="👤 12", infoHash=hash, fileIdx=1 },
    new { name="Torrentio\n4k", title="sem seeds", infoHash=new string('c',40), fileIdx=0 },
    new { name="Torrentio\n2160p", title="👤 4", infoHash=new string('d',40), fileIdx=0 } } }));
var candidate = TorrentSource.Select(result.RootElement);
Check(candidate?.Hash == hash && candidate.Seeds == 12 && candidate.FileIndex == 1, "Escolhe maior seed 4K, ignora 1080p e desconhecidos");
using var missing = JsonDocument.Parse("{\"streams\":[]}");
Check(TorrentSource.Select(missing.RootElement) is null, "Sem fonte não inventa qualidade");
var downloadRoot = Path.Combine(automationDirectory, "done"); Directory.CreateDirectory(downloadRoot);
var mediaFiles = new MediaFiles(downloadRoot);
var request2 = new DownloadRequest("movie", "tt7654321", "Fixture 4K", "magnet:?xt=urn:btih:"+hash, 1);
var queued = downloads.QueueDownload(request2);
var handler = new QbitFixture(downloadRoot, hash);
using var client = new QbitClient("http://127.0.0.1:8082", handler);
using var downloadWorker = new DownloadWorker(downloads, mediaFiles, automation);
await downloadWorker.Process(queued, client, CancellationToken.None);
var durable = downloads.Downloads().Single(j=>j.Id==queued.Id);
Check(durable.Hash == hash && handler.Adds == 1 && handler.AddBody.Contains("downloadPath=" + Uri.EscapeDataString(customNew)) && handler.AddBody.Contains("stopped=true"), "Magnet usa pasta personalizada; hash salvo antes do retorno");
await downloadWorker.Process(durable, client, CancellationToken.None);
Check(handler.Adds == 1 && downloads.Downloads().Single(j=>j.Id==queued.Id).Selected, "Recuperação por hash não duplica torrent; seleciona vídeo");
Check(handler.Commands.Any(c=>c.Contains("id=0") && c.Contains("priority=0")), "Desmarca outros arquivos do pacote");
durable = downloads.Downloads().Single(j=>j.Id==queued.Id);
await downloadWorker.Process(durable, client, CancellationToken.None);
Check(downloads.Media().Count == 0, "Arquivo incompleto não publicado");
handler.Complete = true; handler.Moving = true;
await File.WriteAllBytesAsync(Path.Combine(downloadRoot,"video.mp4"), [1,2,3,4]);
await downloadWorker.Process(durable, client, CancellationToken.None);
Check(downloads.Media().Count == 0, "Arquivo movendo não publicado");
handler.Moving = false;
await File.WriteAllBytesAsync(Path.Combine(downloadRoot,"video.mp4"), [1,2,3]);
await downloadWorker.Process(durable, client, CancellationToken.None);
durable = downloads.Downloads().Single(j=>j.Id==queued.Id);
Check(downloads.Media().Count == 0 && durable.Error is not null, "Tamanho divergente não publica e informa recuperação");
await downloadWorker.Process(durable, client, CancellationToken.None);
Check(handler.Commands.Count(c=>c.Contains("/recheck?")) == 1, "Divergência solicita uma verificação sem repetir a cada ciclo");
await File.WriteAllBytesAsync(Path.Combine(downloadRoot,"video.mp4"), [1,2,3,4]);
await downloadWorker.Process(durable, client, CancellationToken.None);
Check(downloads.Media().Single().FileName == "video.mp4" && Directory.GetFiles(downloadRoot).Length == 1, "Publica arquivo original sem cópia");
Check(downloads.Downloads().Single(j=>j.Id==queued.Id).State == "Ready", "Conclusão persistida");
Check(downloads.Downloads().Single(j=>j.Id==queued.Id).Error is null, "Recuperação limpa diagnóstico");
Check(mediaFiles.Resolve("../source.mp4") is null, "Traversal de publicação recusado");
var video = downloads.Media().Single();
await File.WriteAllBytesAsync(Path.Combine(downloadRoot, "other.mp4"), [5,6,7,8]);
using var deleting = new DownloadWorker(downloads, mediaFiles, automation, () => new QbitClient("http://127.0.0.1:8082", new QbitFixture(downloadRoot, hash) { Adds = 1, Complete = true }));
Check(await deleting.Delete(video.Id, CancellationToken.None), "Exclusão física de fixture gerenciada");
Check(!File.Exists(Path.Combine(downloadRoot,"video.mp4")) && File.Exists(Path.Combine(downloadRoot,"other.mp4")), "Apaga só o vídeo registrado, mantém outro arquivo do pacote");
Check(downloads.Media().Count == 0 && downloads.Downloads().Single(j=>j.Id==queued.Id).State == "Removed", "Exclusão retira catálogo e impede republicação");
// Real deletion only in isolated fixtures; injected time avoids waiting 72 hours.
var cleanDir = Path.Combine(directory, "cleanup"); Directory.CreateDirectory(cleanDir);
var cleanRoot = Path.Combine(cleanDir, "done"); Directory.CreateDirectory(cleanRoot);
var cleanRepo = new Repository(cleanDir);
var cleanSettings = new AutomationSettings(cleanDir);
var cleanFiles = new MediaFiles(cleanRoot);
using var cleaner = new DownloadWorker(cleanRepo, cleanFiles, cleanSettings,
    () => new QbitClient("http://127.0.0.1:8082", new QbitFixture(cleanRoot, hash)));
foreach (var fixture in new[] { ("movie", "tt1111111", "movie.mp4"), ("series", "tt2222222:1:1", "episode.mp4"), ("series", "tt2222222:1:2", "keep.mp4") })
{
    await File.WriteAllBytesAsync(Path.Combine(cleanRoot, fixture.Item3), [1,2,3,4]);
    cleanRepo.Register(new(fixture.Item2, fixture.Item1, fixture.Item2.Split(':')[0], fixture.Item2, "Fixture", fixture.Item3, null, null));
}
Check(!Repository.PlaybackCompleted(899,1000) && Repository.PlaybackCompleted(900,1000) && !Repository.PlaybackCompleted(1,0) && !Repository.PlaybackCompleted(1001,1000), "Conclus?o exige 90%, dura??o v?lida e posi??o dentro do v?deo");
cleanRepo.Record("player","movie","tt1111111","start",950,1000,null);
Check(cleanRepo.CleanupEntries().Count==0,"Start n?o presume conclus?o");
cleanRepo.Record("player","movie","tt1111111","pause",900,1000,null);
var movieCleanup=cleanRepo.CleanupEntries().Single();
Check(movieCleanup.DeleteAfter-movieCleanup.WatchedAt==TimeSpan.FromHours(72),"90% agenda 72h");
cleanRepo.Record("player","movie","tt1111111","stop",950,1000,null);
Check(cleanRepo.CleanupEntries().Single().DeleteAfter==movieCleanup.DeleteAfter,"Duplicatas n?o adiam prazo");
cleanRepo.Record("library","movie","tt1111111","unwatched",null,null,null);
Check(cleanRepo.CleanupEntries().Count==0,"Unwatched cancela filme");
cleanRepo.Record("library","series","tt2222222","watched",null,null,"tt2222222:1:1");
Check(cleanRepo.CleanupEntries().Count==0,"Epis?dio individual n?o agenda temporada");
using var seasonMeta=JsonDocument.Parse("""{"meta":{"id":"tt2222222","status":"Ended","videos":[{"id":"tt2222222:1:1","released":"2020-01-01"},{"id":"tt2222222:1:2","released":"2020-01-02"}]}}""");
cleanRepo.ApplySeasonMetadata("tt2222222",seasonMeta.RootElement,DateTimeOffset.UtcNow);
Check(cleanRepo.CleanupEntries().Count==0,"Maior epis?dio local n?o substitui ?ltimo dos metadados");
cleanRepo.Record("player","series","tt2222222:1:2","stop",900,1000,null);
cleanRepo.ApplySeasonMetadata("tt2222222",seasonMeta.RootElement,DateTimeOffset.UtcNow);
Check(cleanRepo.CleanupEntries().Count==2,"?ltimo epis?dio agenda temporada inteira");
cleanRepo.Record("library","series","tt2222222","unwatched",null,null,"tt2222222:1:1");
cleanRepo.ApplySeasonMetadata("tt2222222",seasonMeta.RootElement,DateTimeOffset.UtcNow);
Check(cleanRepo.CleanupEntries().Count==0,"Unwatched cancela temporada e impede reagendamento");
cleanRepo.Record("library","series","tt2222222","watched",null,null,"tt2222222:1:1");
cleanRepo.ApplySeasonMetadata("tt2222222",seasonMeta.RootElement,DateTimeOffset.UtcNow);
var seasonDue=cleanRepo.CleanupEntries().Max(e=>e.DeleteAfter);
using(var busy=File.Open(Path.Combine(cleanRoot,"keep.mp4"),FileMode.Open,FileAccess.Read,FileShare.None))
    await cleaner.RunCleanup(seasonDue,CancellationToken.None);
Check(cleanRepo.Media().Count==3 && File.Exists(Path.Combine(cleanRoot,"episode.mp4")),"Grupo bloqueado ? validado antes de apagar primeiro arquivo");
await cleaner.RunCleanup(seasonDue.AddHours(2),CancellationToken.None);
Check(cleanRepo.Media().Count==1 && cleanRepo.CleanupEntries().All(e=>e.Completed),"Retry remove temporada como grupo");
cleanRepo.Record("library","movie","tt9999999","watched",null,null,null);
await cleaner.RunCleanup(DateTimeOffset.UtcNow.AddDays(4),CancellationToken.None);
Check(cleanRepo.CleanupEntries().Single(e=>e.VideoId=="tt9999999").Completed,"Entrada ?rf? ? encerrada");
var recoverDir=Path.Combine(directory,"recover");Directory.CreateDirectory(recoverDir);var recovery=new Repository(recoverDir);
recovery.Record("player","movie","tt30825738","stop",950,1000,null);
recovery.Record("player","movie","tt5555555","stop",950,1000,null);
recovery.Record("library","movie","tt5555555","unwatched",null,null,null);
recovery.RecoverWatchedHistory();
var recovered=recovery.CleanupEntries().Single();recovery.RecoverWatchedHistory();
Check(recovered.VideoId=="tt30825738" && recovered.DeleteAfter>DateTimeOffset.UtcNow.AddHours(71) && recovery.CleanupEntries().Count==1,"Recupera??o ?nica respeita unwatched e concede novo prazo");
var sharedDir=Path.Combine(directory,"cleanup-shared");Directory.CreateDirectory(sharedDir);var sharedRepo=new Repository(sharedDir);
foreach(var pair in new[]{("tt3333333:1:1","video.mp4"),("tt3333333:1:2","other.mp4")})
{
    await File.WriteAllBytesAsync(Path.Combine(sharedDir,pair.Item2),[1,2,3,4]);
    sharedRepo.Register(new(pair.Item1,"series","tt3333333",pair.Item1,"Fixture",pair.Item2,1,int.Parse(pair.Item1.Split(':')[2])));
    var sharedJob=sharedRepo.QueueDownload(new("series",pair.Item1));sharedRepo.SaveDownload(sharedJob with{Hash=hash,State="Ready"});
}
var sharedHandlerCleanup=new QbitFixture(sharedDir,hash){Adds=1,Complete=true};
using var sharedCleaner=new DownloadWorker(sharedRepo,new MediaFiles(sharedDir),new AutomationSettings(sharedDir),()=>new QbitClient("http://127.0.0.1:8082",sharedHandlerCleanup));
var singlePreview=await sharedCleaner.PreviewDelete("tt3333333:1:1",false,CancellationToken.None);
Check(singlePreview!.Blockers.Any(b=>b.Contains("tt3333333:1:2")),"Pr?via identifica epis?dio que compartilha torrent");
var fullPreview=await sharedCleaner.PreviewDelete("tt3333333:1:1",true,CancellationToken.None);
Check(fullPreview!.Items.Length==2 && fullPreview.Blockers.Length==0,"Pr?via da temporada inclui grupo inteiro");
var lockedGroup=false;
using(var locked=File.Open(Path.Combine(sharedDir,"other.mp4"),FileMode.Open,FileAccess.Read,FileShare.None))
    try{await sharedCleaner.Delete("tt3333333:1:1",CancellationToken.None,true,fullPreview.Token);}catch(IOException){lockedGroup=true;}
Check(lockedGroup && sharedRepo.Media().Count==2 && !sharedHandlerCleanup.Commands.Any(c=>c.Contains("/delete")),"Locked group is preserved before torrent removal");
Check(sharedHandlerCleanup.Commands.Any(c=>c.Contains("/stop")) && sharedHandlerCleanup.Commands.Any(c=>c.Contains("/start")),"Preflight failure restores running torrent");
Check(await sharedCleaner.Delete("tt3333333:1:1",CancellationToken.None,true,fullPreview.Token),"Exclus?o manual da temporada");
Check(sharedRepo.Media().Count==0 && sharedHandlerCleanup.Commands.Count(c=>c.Contains("/delete"))==1,"Torrent removido uma ?nica vez mantendo outros arquivos");
// A managed torrent can be resolved by its exact path even with no persisted download job.
sharedRepo.Register(new("lost-job","movie","tt6666666","tt6666666","Fixture","video.mp4",null,null));
await File.WriteAllBytesAsync(Path.Combine(sharedDir,"video.mp4"),[1,2,3,4]);sharedHandlerCleanup.Adds=1;
Check(await sharedCleaner.Delete("lost-job",CancellationToken.None),"V?nculo C4K ausente recuperado pelo caminho real");
sharedRepo.Register(new("missing","movie","tt7777777","tt7777777","Missing","absent.mp4",null,null));
Check(await sharedCleaner.Delete("missing",CancellationToken.None),"Cadastro de arquivo ausente pode ser removido");
sharedRepo.Register(new("external","movie","tt8888888","tt8888888","External","video.mp4",null,null));
await File.WriteAllBytesAsync(Path.Combine(sharedDir,"video.mp4"),[1,2,3,4]);sharedHandlerCleanup.Adds=1;sharedHandlerCleanup.External=true;
var externalPreview=await sharedCleaner.PreviewDelete("external",false,CancellationToken.None);
Check(externalPreview!.ExternalTasks.Length==1,"Pr?via informa tarefa externa e todos os arquivos preservados");
var externalBlocked=false;try{await sharedCleaner.Delete("external",CancellationToken.None);}catch(InvalidOperationException){externalBlocked=true;}
Check(externalBlocked && File.Exists(Path.Combine(sharedDir,"video.mp4")),"Tarefa externa exige confirma??o expl?cita");
var staleBlocked=false;try{await sharedCleaner.Delete("external",CancellationToken.None,false,"old-preview",true);}catch(InvalidOperationException){staleBlocked=true;}
Check(staleBlocked,"Pr?via antiga n?o autoriza exclus?o");
Check(await sharedCleaner.Delete("external",CancellationToken.None,false,externalPreview.Token,true),"Confirma??o da pr?via autoriza tarefa externa mantendo demais arquivos");
var airingDir=Path.Combine(directory,"airing");Directory.CreateDirectory(airingDir);var airing=new Repository(airingDir);
airing.Register(new("airing","series","tt2222222","tt2222222:1:2","Airing","video.mp4",1,2));
airing.Record("library","series","tt2222222","watched",null,null,"tt2222222:1:2");
using(var airingJson=JsonDocument.Parse(seasonMeta.RootElement.GetRawText().Replace("Ended","Returning Series")))
    airing.ApplySeasonMetadata("tt2222222",airingJson.RootElement,DateTimeOffset.UtcNow);
Check(airing.CleanupEntries().Count==0,"Temporada em lan?amento sem limite confirmado n?o agenda exclus?o");
using(var futureJson=JsonDocument.Parse(seasonMeta.RootElement.GetRawText().Replace("2020-01-02","2099-01-02")))
    airing.ApplySeasonMetadata("tt2222222",futureJson.RootElement,DateTimeOffset.UtcNow);
Check(airing.CleanupEntries().Count==0,"Epis?dios futuros impedem exclus?o da temporada");
sharedRepo.Register(new("s1","series","tt9999998","tt9999998:1:1","S1","video.mp4",1,1));
sharedRepo.Register(new("s2","series","tt9999998","tt9999998:2:1","S2","other.mp4",2,1));
await File.WriteAllBytesAsync(Path.Combine(sharedDir,"video.mp4"),[1,2,3,4]);sharedHandlerCleanup.Adds=1;sharedHandlerCleanup.External=false;
var crossSeason=await sharedCleaner.PreviewDelete("s1",true,CancellationToken.None);
Check(crossSeason!.Blockers.Any(b=>b.Contains("tt9999998:2:1")),"Torrent com v?rias temporadas protege temporada fora da sele??o");
foreach (var modern in new[] { true, false })
{
    using var authClient = new QbitClient("http://127.0.0.1:8082", new AuthenticationFixture(modern));
    Check(await authClient.Connect("fixture", "fixture", CancellationToken.None) == "v5.3.0", modern ? "Login 204 vazio confirma sessão" : "Login legado 200 confirma sessão");
    await authClient.Post("torrents/add", new() { ["urls"] = "fixture" }, CancellationToken.None);
    Check(true, modern ? "Magnet aceita sucesso 204 vazio" : "Magnet aceita sucesso legado 200/Ok.");
}
using (var failedAuth = new QbitClient("http://127.0.0.1:8082", new AuthenticationFixture(false, true)))
{
    var rejected = false;
    try { await failedAuth.Connect("fixture", "wrong", CancellationToken.None); }
    catch (InvalidOperationException) { rejected = true; }
    Check(rejected, "Login legado 200/Fails não vira falso sucesso");
}
foreach (var scenario in new[] {
    (HttpStatusCode.OK,"{\"success_count\":1,\"failure_count\":0,\"pending_count\":0}",true),
    (HttpStatusCode.Accepted,"{\"success_count\":0,\"failure_count\":0,\"pending_count\":1}",true),
    (HttpStatusCode.OK,"{\"success_count\":0,\"failure_count\":1,\"pending_count\":0}",false),
    (HttpStatusCode.OK,"unexpected",false) })
{
    using var addClient = new QbitClient("http://127.0.0.1:8082", new AddResultFixture(scenario.Item1,scenario.Item2));
    var accepted = true;
    try { await addClient.Post("torrents/add", new() { ["urls"]="fixture" }, CancellationToken.None); }
    catch (InvalidOperationException) { accepted = false; }
    Check(accepted == scenario.Item3, "Interpreta resultado JSON/sucesso assíncrono/recusa sem falso positivo");
}
using (var titleJson = JsonDocument.Parse("{\"meta\":{\"id\":\"tt12300742\",\"name\":\"Bugonia\",\"year\":\"2025\"}}"))
{
    Check(MediaNames.FromMeta(titleJson.RootElement,"tt12300742") == "Bugonia (2025)", "Título público com ano");
    Check(MediaNames.FromMeta(titleJson.RootElement,"tt7654321") is null, "Não associa título de outro IMDb");
}
Check(MediaNames.Display(new("series","tt1234567:2:3","Série")) == "Série — T02E03", "Nome do torrent distingue episódio");
Check(handler.AddBody.Contains("rename=Fixture+4K") && handler.AddBody.Contains("dn%3DFixture%25204K"), "Título enviado como display name e dn sem renomear arquivo");
var now = DateTimeOffset.Parse("2026-11-16T18:00:00Z");
using var episodeJson = JsonDocument.Parse(JsonSerializer.Serialize(new { meta = new { id="tt1234567", videos = new[] {
    new { id="tt1234567:0:1", released="2020-01-01T00:00:00Z" },
    new { id="tt1234567:1:1", released="2020-01-01T00:00:00Z" },
    new { id="tt1234567:1:2", released="2020-01-02T00:00:00Z" },
    new { id="tt1234567:2:1", released="2021-01-01T00:00:00Z" },
    new { id="tt1234567:2:2", released="2030-01-01T00:00:00Z" } } } }));
var episodePlan = EpisodePlanner.Next(episodeJson.RootElement,"tt1234567","tt1234567:1:1",now);
var firstPlan=EpisodePlanner.First(episodeJson.RootElement,"tt1234567",now);
Check(firstPlan.VideoIds.SequenceEqual(new[]{"tt1234567:1:1","tt1234567:1:2"}), "Biblioteca seleciona os dois primeiros episódios e ignora especiais");
var initialDir=Path.Combine(directory,"library-initial");Directory.CreateDirectory(initialDir);var initialRepo=new Repository(initialDir);
initialRepo.Record("library","series","tt1234567","libraryAdd",null,null,null,true);
var initialObserved=initialRepo.WatchedPlans().Single();initialRepo.ApplyWatched(initialObserved,firstPlan);
initialRepo.Record("library","series","tt1234567","libraryAdd",null,null,null,true);
initialRepo.ApplyWatched(initialObserved,firstPlan);
Check(initialRepo.Downloads().Count==2, "Adição repetida assegura só dois episódios sem duplicar");
initialRepo.Record("library","series","tt1234567","watched",null,null,"tt1234567:1:2",true);
initialRepo.Record("library","series","tt1234567","libraryAdd",null,null,null,true);
Check(initialRepo.WatchedPlans().Single() is {FromBeginning:false,Anchor:"tt1234567:1:2"}, "Watched avança e nova adição não reinicia série");
initialRepo.ApplyWatched(initialObserved,new(["tt1234567:9:1"],false));
Check(initialRepo.Downloads().Count==2, "Resposta inicial atrasada não sobrescreve avanço watched");
Check(episodePlan.VideoIds.SequenceEqual(new[]{"tt1234567:1:2","tt1234567:2:1"}), "Watched encontra dois sucessores incluindo próxima temporada");
Check(EpisodePlanner.Next(episodeJson.RootElement,"tt1234567","tt1234567:2:1",now) is { WaitingForRelease:true,VideoIds.Length:0 }, "Próximo episódio futuro não é baixado");
Check(EpisodePlanner.Next(episodeJson.RootElement,"tt1234567","tt1234567:2:2",now).VideoIds.Length==0, "Fim da lista não inventa episódios");
var watchDir=Path.Combine(directory,"watched"); Directory.CreateDirectory(watchDir); var watchRepo=new Repository(watchDir);
watchRepo.Record("player","series","tt1234567:1:1","start",0,1000,null,true);
Check(watchRepo.WatchedPlans().Single() is {SeriesId:"tt1234567",Anchor:"tt1234567:1:1",FromBeginning:false}, "Player start de episódio cria plano ancorado no episódio reproduzido");
watchRepo.Record("player","series","tt1234567:1:1","pause",500,1000,null,true);
Check(watchRepo.WatchedPlans().Count==1, "Player pause não altera o episódio âncora");
watchRepo.Record("player","series","tt1234567","start",0,1000,null,true);
Check(watchRepo.WatchedPlans().Count==1, "Player start sem ID de episódio não cria plano adicional");
watchRepo.Record("library","series","tt1234567","watched",null,null,"tt1234567:1:1",true);
var observed=watchRepo.WatchedPlans().Single();
Check(new Repository(watchDir).WatchedPlans().Single().Anchor=="tt1234567:1:1", "Watched e intenção persistem após reinício");
watchRepo.ApplyWatched(observed,episodePlan);
watchRepo.ApplyWatched(observed,episodePlan);
Check(watchRepo.Downloads().Count==2, "Dois episódios persistidos sem duplicar ao repetir processamento");
watchRepo.Record("library","series","tt1234567","watched",null,null,"tt1234567:1:2,tt1234567:2:1",true);
Check(watchRepo.WatchedPlans().Single().Anchor=="tt1234567:2:1", "Marcações em lote usam o último episódio");
watchRepo.Record("library","series","tt1234567","watched",null,null,"tt1234567:1:1",true);
Check(watchRepo.WatchedPlans().Single().Anchor=="tt1234567:2:1", "Evento antigo não retrocede acompanhamento");
watchRepo.ApplyWatched(observed,new(["tt1234567:2:2"],false));
Check(watchRepo.Downloads().Count==2, "Resposta atrasada de metadados não enfileira sob âncora antiga");
watchRepo.Record("library","series","tt7654321","watched",null,null,null,true);
Check(watchRepo.WatchedPlans().Single(p=>p.SeriesId=="tt7654321").State=="NeedsEpisode", "Série inteira sem episódio pede identificação");
watchRepo.Record("library","series","tt7654321","libraryAdd",null,null,null,true);
Check(watchRepo.WatchedPlans().Single(p=>p.SeriesId=="tt7654321").FromBeginning, "Adicionar série sem episódio conhecido prepara o início");
var shared0=downloads.QueueDownload(new("series","tt7654321:1:1","Shared", "magnet:?xt=urn:btih:"+hash,0));
var shared1=downloads.QueueDownload(new("series","tt7654321:1:2","Shared", "magnet:?xt=urn:btih:"+hash,1));
downloads.SaveDownload(shared0=shared0 with { Hash=hash,FileIndex=0 });downloads.SaveDownload(shared1 with { Hash=hash,FileIndex=1 });
var sharedHandler=new QbitFixture(downloadRoot,hash){Adds=1};using var sharedClient=new QbitClient("http://127.0.0.1:8082",sharedHandler);
await downloadWorker.Process(shared0,sharedClient,CancellationToken.None);
Check(sharedHandler.Commands.Any(c=>c.Contains("id=0%7C1")&&c.Contains("priority=1"))&&!sharedHandler.Commands.Any(c=>c.Contains("priority=0")), "Pacote compartilhado preserva ambos os episódios selecionados");
var readyWatchDir=Path.Combine(directory,"watched-ready");Directory.CreateDirectory(readyWatchDir);var readyWatch=new Repository(readyWatchDir);
readyWatch.Register(new("ready-episode","series","tt1234567","tt1234567:1:2","Ready","video.mp4",1,2));
readyWatch.Record("library","series","tt1234567","watched",null,null,"tt1234567:1:1",true);
readyWatch.ApplyWatched(readyWatch.WatchedPlans().Single(),episodePlan);
Check(readyWatch.Downloads().Single().Request.VideoId=="tt1234567:2:1", "Não baixa novamente episódio já cadastrado como pronto");
var failedNext=readyWatch.Downloads().Single();readyWatch.SaveDownload(failedNext with {State="Failed",Error="fixture"});
readyWatch.ApplyWatched(readyWatch.WatchedPlans().Single(),episodePlan);
Check(readyWatch.Downloads().Single().State=="Failed", "Reavaliação não repete falha de download silenciosamente");
Console.WriteLine($"PASS: {checks} verificações de migração, proteção, seleção e automação com API simulada.");

sealed class AddResultFixture(HttpStatusCode status, string body) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
}

sealed class AuthenticationFixture(bool modern, bool fail = false) : HttpMessageHandler
{
    private bool loggedIn;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri!.AbsolutePath.EndsWith("/login"))
        {
            loggedIn = !fail;
            return Task.FromResult(new HttpResponseMessage(modern ? HttpStatusCode.NoContent : HttpStatusCode.OK)
                { Content = new StringContent(modern ? "" : fail ? "Fails." : "Ok.") });
        }
        if (request.RequestUri.AbsolutePath.EndsWith("/add"))
            return Task.FromResult(new HttpResponseMessage(modern ? HttpStatusCode.NoContent : HttpStatusCode.OK) { Content = new StringContent(modern ? "" : "Ok.") });
        return Task.FromResult(new HttpResponseMessage(loggedIn ? HttpStatusCode.OK : HttpStatusCode.Forbidden) { Content = new StringContent(loggedIn ? "v5.3.0" : "Forbidden") });
    }
}

sealed class QbitFixture(string root, string hash) : HttpMessageHandler
{
    public int Adds; public string AddBody = ""; public bool Complete; public bool Moving; public bool External;
    public List<string> Commands = [];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        if (request.Method == HttpMethod.Post) { Commands.Add(path+"?"+body); if(path.EndsWith("/add")){Adds++;AddBody=body;} if(path.EndsWith("/delete")) Adds=0; return Response("Ok."); }
        if (path.EndsWith("/info")) return Response(JsonSerializer.Serialize(Adds==0 ? Array.Empty<object>() : new object[] {new { hash, tags=External?"":"C4K", save_path=root, state=Moving?"moving":"stalledUP", amount_left=Complete?0:4 }}));
        if (path.EndsWith("/files")) return Response(JsonSerializer.Serialize(new[] {
            new { index=0,name="other.mp4",progress=0.0,size=4 },new { index=1,name="video.mp4",progress=Complete?1.0:0.5,size=4 } }));
        return Response("v5.3.0");
    }
    private static HttpResponseMessage Response(string text)=>new(HttpStatusCode.OK){Content=new StringContent(text)};
}
