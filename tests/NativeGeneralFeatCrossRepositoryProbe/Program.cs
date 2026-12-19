using System.Text.Json;
using CharacterSheet.Domain.Characters;
using CharacterSheet.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using RulesCore.Content;
using RulesCore.Mechanics;
using RulesCore.Host;
using Npgsql;

if (args.Length != 1) throw new ArgumentException("Supply Rules Core data/rulesets path.");
var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(args[0], "first-party-001"));
var db = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ConnectionStrings__CharacterSheet"))
    { Database = "paired_feat_" + Guid.NewGuid().ToString("N") };
var actor = Guid.NewGuid();
var id = Guid.NewGuid();
var track = Guid.NewGuid();
var key = track.ToString("D");
var scores = new Dictionary<string,int> { ["strength"]=20,["dexterity"]=12,["constitution"]=14,["wisdom"]=12,["intelligence"]=10,["charisma"]=16 };
var primary = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint, scores, [new("class.bard", 4, key)],
    Skills: new Dictionary<string,NativeSkillTraining> { ["skill.arcana"]=new(Proficient:true), ["skill.appraise"]=new(Proficient:true) },
    Competencies: new Dictionary<string,NativeSkillTraining>(), AbilityScoresAreBaseInputs:true);
var history = new List<NativeEarnedDecisionHistory>();
var expression = NativeBardPainting.ExpressionId;
var artistic = NativeBardArtisticAdvancement.Initialize(catalog,key,expression)!;
var expertise = new Dictionary<string,string> {
    [key+":expertise:2:1"]="skill.arcana",[key+":expertise:2:2"]="skill.appraise" };
var wire = new JsonSerializerOptions(JsonSerializerDefaults.Web);
for (int i=1;i<=2;i++) {
  artistic = NativeBardArtisticAdvancement.Advance(catalog,artistic,i-1,i,i-1,null).State!;
  history.Add(new(i,[new(NativeBardAcquisition.DecisionId,JsonSerializer.SerializeToElement(
     new NativeBardAcquisitionOutcome(expression,artistic.Levels[^1],i==2?expertise:new()),wire))]));
}
var build = new NativeClassDecisionRequest(actor,id,2,0,catalog.RulesetId,catalog.Fingerprint,
    "class.bard",track,track,3,new Dictionary<string,string>{["specialization"]=NativeBardPaintingTechniques.CubismId},
    primary with { Advancements=[new("class.bard",3,key)] },history);
var at3=NativeClassDecisionPlanner.Resolve(catalog,build,default);
Check(at3.Status=="resolved","Bard 3 history failed: "+at3.Status); history.Add(new(3,at3.Plan!.Decisions));
var at4=NativeClassDecisionPlanner.Resolve(catalog,build with { TargetLevel=4,Primary=primary,
    Selections=new Dictionary<string,string>() },default);
Check(at4.Status=="resolved","Bard 4 history failed: "+at4.Status); history.Add(new(4,at4.Plan!.Decisions));
var options=new DbContextOptionsBuilder<CharacterSheetDbContext>().UseNpgsql(db.ConnectionString).Options;
long revision;
string eventId="earned-feat:paired";
string slot="general-feat:character-level:4";
await using (var context=new CharacterSheetDbContext(options)) {
  await context.Database.MigrateAsync();
  await new PostgresCharacterSheetStore(context).GetOrCreateAsync(id);
  var store = new PostgresCharacterStateStore(context);
  var root=(await store.GetAsync(id))!;
  revision=root.MutationRevision;
  var scope=new NativeRecipientFeatScope(actor,id,revision,catalog.RulesetId,catalog.Fingerprint);
  var authority=new Owner(new(scope,[],[],[]),4,scores);
  var prior=NativeRecipientFeatAcquisition.Restore(catalog,scope,authority).Restored;
  var current=NativeClassDecisionPlanner.Resolve(catalog,build with { CharacterRevision=revision, TargetLevel=4,
      Operation="project", Primary=primary, Selections=new Dictionary<string,string>() },default,prior);
  Check(current.Status=="resolved" && current.Projection!.Values["ability.strength.score"].Value==20,
      "Expected unspent level-four feat and ability 20");
  Check(current.Projection!.GeneralFeatOpportunities!.Single().Id==slot,"Shared opportunity missing");
  var selected=NativeRecipientFeatAcquisition.Plan(catalog,
     new(scope,eventId,"feat.ability-score-improvement",slot,NativeGeneralFeatProgression.RuleId,"strength,strength"),authority);
  Check(selected.Status=="ready-for-owner-commit","Core failed to stage: "+selected.Status);
  var r=selected.Receipt!;
  var receipt=new CharacterEarnedFeatReceipt(r.EventId,id,Guid.NewGuid(),revision,catalog.Fingerprint,r.FeatId,r.OpportunityId,r.SourceOccurrenceId,r.AbilityAllocation);
  await store.CommitVerifiedIntegerBatchAsync(id,new(revision,[receipt.EventId],[],ExpectedOriginRevision:0,EarnedFeat:receipt),DateTimeOffset.UtcNow.AddSeconds(1));
}
await using (var reload=new CharacterSheetDbContext(options)) {
  var store = new PostgresCharacterStateStore(reload);
  var root=(await store.GetAsync(id))!;
  Check(root.MutationRevision==revision+1,"Character revision failed to advance exactly once");
  var receipt=(await store.GetEarnedFeatReceiptsAsync(id)).Single();
  Check(root.AdvancementEntries.Single().Id==receipt.AdvancementEntryId,"Saved row lacked receipt binding");
  var events=await store.GetVerifiedEventIdsAsync(id);
  var scope=new NativeRecipientFeatScope(actor,id,root.MutationRevision,catalog.RulesetId,catalog.Fingerprint);
  var persisted=new NativeRecipientFeatReceipt(receipt.EventId,receipt.FeatId,receipt.OpportunityId,receipt.SourceOccurrenceId,
      receipt.ExpectedRevision+1,receipt.AbilityAllocation);
  var authority=new Owner(new(scope,[persisted],events,[slot]),4,scores);
  var restored=NativeRecipientFeatAcquisition.Restore(catalog,scope,authority);
  Check(restored.Status=="resolved","Core refused actual journal receipt");
  var projected=NativeClassDecisionPlanner.Resolve(catalog,build with { CharacterRevision=root.MutationRevision, TargetLevel=4,
      Operation="project", Primary=primary, Selections=new Dictionary<string,string>() },default,restored.Restored);
  Check(projected.Status=="resolved","Paired projection failed: "+projected.Status);
  Check(projected.Projection!.Values["ability.strength.score"].Value==22,"Expected durable Strength 22 after reload");
  Check(!projected.Projection.FeatureIds.Any(f=>f.Contains("ability-score-improvement-level")), "Legacy class ASI was double-counted");
  var replay=NativeRecipientFeatAcquisition.Plan(catalog,
      new(scope,"second-event","feat.ability-score-improvement",slot,NativeGeneralFeatProgression.RuleId,"strength,strength"),authority);
  Check(replay.Status=="duplicate-acquisition","Same opportunity not rejected");
}
var skilledCharacter = Guid.NewGuid();
const string training = "competency.cooking,competency.brewing,competency.alchemy";
await using (var context = new CharacterSheetDbContext(options))
{
    await new PostgresCharacterSheetStore(context).GetOrCreateAsync(skilledCharacter);
    var store = new PostgresCharacterStateStore(context);
    var root = (await store.GetAsync(skilledCharacter))!;
    var scope = new NativeRecipientFeatScope(actor, skilledCharacter, root.MutationRevision,
        catalog.RulesetId, catalog.Fingerprint);
    var authority = new Owner(new(scope, [], [], []), 4, scores);
    var plan = NativeRecipientFeatAcquisition.Plan(catalog,
        new(scope, "earned-feat:skilled", "feat.skilled", slot, NativeGeneralFeatProgression.RuleId,
            TrainingAllocation: training), authority);
    Check(plan.Status == "ready-for-owner-commit", "Core refused native Skilled selections: " + plan.Status);
    var r = plan.Receipt!;
    var receipt = new CharacterEarnedFeatReceipt(r.EventId, skilledCharacter, Guid.NewGuid(), root.MutationRevision,
        catalog.Fingerprint, r.FeatId, r.OpportunityId, r.SourceOccurrenceId, r.AbilityAllocation, r.TrainingAllocation);
    await store.CommitVerifiedIntegerBatchAsync(skilledCharacter, new(root.MutationRevision, [r.EventId], [],
        ExpectedOriginRevision: 0, EarnedFeat: receipt), DateTimeOffset.UtcNow.AddSeconds(1));
}
await using (var context = new CharacterSheetDbContext(options))
{
    var store = new PostgresCharacterStateStore(context);
    var root = (await store.GetAsync(skilledCharacter))!;
    var stored = (await store.GetEarnedFeatReceiptsAsync(skilledCharacter)).Single();
    Check(stored.TrainingAllocation == training && stored.AbilityAllocation is null, "Skilled training receipt did not round trip");
    var scope = new NativeRecipientFeatScope(actor, skilledCharacter, root.MutationRevision, catalog.RulesetId, catalog.Fingerprint);
    var receipt = new NativeRecipientFeatReceipt(stored.EventId, stored.FeatId, stored.OpportunityId,
        stored.SourceOccurrenceId, stored.ExpectedRevision + 1, stored.AbilityAllocation, stored.TrainingAllocation);
    var events = await store.GetVerifiedEventIdsAsync(skilledCharacter);
    var restored = NativeRecipientFeatAcquisition.Restore(catalog, scope, new Owner(new(scope, [receipt], events, [slot]), 4, scores));
    Check(restored.Restored?.Scopes.Single().Acquisitions.Single().Grants
        .Count(g => g.EffectKind == "competency-ranks" && g.Amount == 1) == 3,
        "Core did not reconstruct the three Skilled training grants");
}
Console.WriteLine("Paired Core + Sheet/PostgreSQL: Strength 20 -> 22 after reload, duplicate opportunity rejected, and three Skilled choices restored.");

static void Check(bool ok,string message) { if (!ok) throw new InvalidOperationException(message); }
sealed class Owner(NativeRecipientFeatEvidence evidence,int total,IReadOnlyDictionary<string,int> scores) : INativeRecipientFeatAcquisitionAuthority {
 public NativeRecipientFeatEvidence? Load(NativeRecipientFeatScope scope)=>scope==evidence.Scope?evidence:null;
 public bool UsesGeneralFeatProgression(NativeRecipientFeatScope scope)=>scope==evidence.Scope;
 public int? ReadEarnedCharacterLevel(NativeRecipientFeatScope scope)=>scope==evidence.Scope?total:null;
 public IReadOnlyDictionary<string,int>? ReadEffectiveAbilityScores(NativeRecipientFeatScope scope)=>scope==evidence.Scope?scores:null;
 public bool AuthorizesAcquisition(NativeRecipientFeatEvidence current,NativeRecipientFeatCommand command)=>current==evidence && command.Scope==evidence.Scope;
}
