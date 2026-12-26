namespace Expedition.Contracts
{
    public enum HospitalStage { Camp, Map, Combat, Report }

    public interface IHospitalSession
    {
        bool IsIsolation { get; }
        int Example { get; }
        int DefaultNormal { get; }
        int DefaultIsolation { get; }
        System.Collections.Generic.IReadOnlyList<RoleInfo> Roles { get; }
        bool IsMain { get; }
        bool IsExample { get; }
        bool CanResumeIsolation { get; }
        HospitalStage Stage { get; }
        void MainGame();
        IResetConfirmation RequestReset();
        void High(bool restart=false);
        void StartExample(int index);
        int NormalRate { get; }
        int HardRate { get; }
        bool Unsaved { get; }
        bool CanRetrySave { get; }
        SaveOutcome LastSave { get; }
        SaveOutcome RetrySave();
        string Notice { get; }
        Reply SetRates(int normal,int hard);
        ICampInput BindCamp();
        ICombatInput BindCombat();
        void BindMap(IMapView view);
        ReportFrame ReadReport();
        System.Collections.Generic.IReadOnlyList<string> History { get; }
        Reply FinishReport();
        IViewLease AttachView();
    }

    public interface IViewLease : System.IDisposable
    {
        bool Active { get; }
    }

    public interface IResetConfirmation
    {
        Reply Confirm();
        void Cancel();
    }

    public interface IPresentation
    {
        void Mount(IHospitalSession hospital);
        void Unmount();
    }
}
