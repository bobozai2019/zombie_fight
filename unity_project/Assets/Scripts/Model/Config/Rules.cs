using System.Collections.Generic;
namespace Expedition
{
    public static class Rules
    {
        // GD-005 v1.2
        public static List<Member> FirstTeam(string id)
        {
            Member New(Job job, int hp, int guard, int speed, int agility) => new() {
                number=1+(int)job, id = id + "-M" + (1 + (int)job), job = job, slot = 1 + (int)job,
                hp = hp, maxHp = hp, guard = guard, maxGuard = guard, speed = speed, agility = agility
            };
            return new() {
                New(Job.战士,100,12,5,4), New(Job.爆破手,85,9,6,6),
                New(Job.护士,65,8,7,7), New(Job.狙击手,70,7,9,9)
            };
        }
        public static List<Room> Hospital()
        {
            var rooms = new List<Room>();
            void Add(string id, string name, int x, int y, params string[] links)
            {
                var room = new Room { id=id, label=name, x=x, y=y, cleared=id=="gate" };
                rooms.Add(room);
                foreach (var link in links)
                {
                    rooms.Find(r => r.id == link).doors.Add(id);
                    room.doors.Add(link);
                }
            }
            Add("gate","院门",0,0);
            Add("hall","候诊厅",1,0,"gate");
            Add("a","走道",2,0,"hall");
            Add("ward","病房",3,0,"a");
            Add("b","走道",4,0,"ward");
            Add("lab","检验科",4,1,"b");
            Add("c","走道",0,1,"gate");
            Add("triage","分诊台",0,2,"c");
            Add("d","走道",1,2,"triage");
            Add("er","急诊室",2,2,"d");
            Add("e","仓储房",3,2,"er");
            Add("office","值班室",4,2,"e","lab");
            Add("cross","联络廊",2,1,"a","er");
            Add("med","治疗室",1,-1,"hall");
            Add("supply","后勤库房",3,3,"e");
            return rooms;
        }
    }
}


