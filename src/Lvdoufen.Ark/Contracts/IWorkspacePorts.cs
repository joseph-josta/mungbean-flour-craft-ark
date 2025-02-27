using System;
using System.Collections.Generic;
using Lvdoufen.Ark.Contracts;
using Lvdoufen.Ark.Models;

namespace Lvdoufen.Ark.Contracts
{
    // WPF 页面只认这几张面孔，后面换成远端库也不用改界面
    public interface IArchiveWorkspace
    {
        Envelope<InheritorProfile> SaveProfile(InheritorProfile profile);
        Envelope<List<InheritorProfile>> SearchProfiles(string keyword, bool onlyActive);
        Envelope<OralNote> AddOralNote(OralNote note);
        Envelope<List<OralNote>> NotesOf(long ownerId);
        Envelope<MediaRef> AttachMedia(MediaRef media);
        Envelope<List<CraftDossier>> DossierHistory(string dossierNo);
        Envelope<CraftDossier> PublishDossier(DossierPublishRequest req);
    }

    public interface IBatchWorkspace
    {
        Envelope<RawBeanBatch> RegisterBatch(BatchRegisterRequest req);
        Envelope<long> SaveSoak(SoakEntryRequest req);
        Envelope<long> SaveSlurry(SlurryEntryRequest req);
        Envelope<long> SaveFerment(FermentEntryRequest req);
        Envelope<long> SaveDrying(DryingEntryRequest req);
        Envelope<InspectionSheet> SaveInspection(InspectEntryRequest req);
        Envelope<List<TimelineNode>> TimelineOf(long batchId);
        Envelope<PageSlice<RawBeanBatch>> RecentBatches(int pageIndex, int pageSize);
    }
    public interface ICalcWorkspace
    {
        Envelope<SlurryResult> Slurry(SlurryEntryRequest req);
        Envelope<ExtractionResult> Extraction(long batchId);
        Envelope<FermentResult> Fermentation(FermentEntryRequest req);
        Envelope<DryingResult> Drying(DryingEntryRequest req);
        Envelope<BatchJudgement> Judge(long batchId);
    }
    public interface IReportWorkspace
    {
        Envelope<List<KpiCard>> Dashboard();
        Envelope<ReportArtifact> ExportMonthly(ReportScope scope, string folder);
        Envelope<List<double>> YieldTrend(int lastNBatches);
    }
}
