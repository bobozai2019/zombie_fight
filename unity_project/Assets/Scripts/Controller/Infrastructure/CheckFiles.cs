#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;

namespace Expedition
{
    public sealed class CheckFiles
    {
        readonly string folder,save;
        public CheckFiles(string root)
        {
            folder=Path.Combine(root,"check-"+Guid.NewGuid().ToString("N"));
            save=Path.Combine(folder,"final.json");
        }

        public Session Open(bool upgrade)
        {
            Directory.CreateDirectory(folder);
            if(upgrade)File.Copy(Path.Combine(Path.GetDirectoryName(folder),"projects-locked.json"),save);
            var session=CampaignStore.Open(save);
            if(session.ReadOnly||session.Snapshot.camp.ProjectsOpen!=upgrade)
                throw new InvalidDataException("自测初始档不可用");
            return session;
        }

        public void Log(string message)=>File.AppendAllText(Path.Combine(folder,"actions.txt"),message+"\n");

        public void Capture(string id,byte[] png)
        {
            if(string.IsNullOrEmpty(id)||Path.GetFileName(id)!=id||id.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
                string.Equals(id,"final",StringComparison.OrdinalIgnoreCase))throw new ArgumentException(nameof(id));
            File.WriteAllBytes(Path.Combine(folder,id+".png"),png);
            if(File.Exists(save))File.Copy(save,Path.Combine(folder,id+".json"));
        }
    }
}
#endif
