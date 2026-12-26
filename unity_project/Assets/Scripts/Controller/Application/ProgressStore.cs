namespace Expedition.Controllers
{
    public enum WriteStatus { Failed, Written, ReadOnly }
    public interface IProgressStore
    {
        WriteStatus Save();
    }
}
