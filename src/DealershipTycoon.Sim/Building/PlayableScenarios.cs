using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Building;

/// <summary>Playable starting businesses. Buildings are existing assets; inventory carries normal car loans.</summary>
public static class PlayableScenarios
{
    public static Simulation Create(ContentDatabase content, string scenarioId, ulong seed)
    {
        var sim = Simulation.NewGame(content, scenarioId, seed);
        Build(sim);
        return sim;
    }
    public static void Build(Simulation sim)
    {
        var layout = sim.Content.Scenarios.Get(sim.State.ScenarioId).Layout;
        if (layout == ScenarioLayout.Starter) { StarterLot.Build(sim); return; }
        sim.MarkEstablished(); // an established dealership already uses every system
        var commands = new List<ISimCommand>();
        void Add(ISimCommand c) => commands.Add(c);
        void Object(string id, int x, int y) => Add(new PlaceObjectCommand(0, id, new(x, y), GridRotation.R0));
        void Room(int x, int y, int width, int height, string floor) => Add(new BuildRoomCommand(0, new(x, y, width, height), floor, Direction.South));
        void Office(int x, int y)
        {
            Room(x, y, 8, 8, "carpet"); Object("desk", x+1, y+1); Object("chair", x+1, y+3); Object("chair", x+3, y+3);
            Object("filing_cabinet", x+5, y+1);
        }
        void Break(int x, int y, int width = 10)
        { Room(x,y,width,8,"linoleum"); Object("break_table",x+1,y+1); Object("coffee_machine",x+width-2,y+1); }
        void Restroom(int x,int y)
        { Room(x,y,6,8,"linoleum"); Object("toilet",x+1,y+1); Object("sink",x+3,y+1); }
        void Parts(int x,int y,int width,int shelves)
        { Room(x,y,width,6,"shop_floor"); for(int i=0;i<shelves;i++) Object("parts_shelf",x+1+3*i,y+1); }
        void Bay(int x,int y,int width,bool equipped,int specialty)
        {
            Room(x,y,width,12,"shop_floor"); Object("vehicle_lift",x+1,y+2); Object("toolbox",x+1,y+9);
            if (equipped)
            {
                Object("compression_tester",x+5,y+9); Object("timing_light",x+6,y+9);
                Object("exhaust_analyzer",x+5,y+10); Object("obd_scanner",x+6,y+10);
                if (specialty == 0) Object("paint_booth",x+4,y+2);
                if (specialty == 1) Object("tire_machine",x+5,y+3);
                if (specialty == 2) Object("alignment_rack",x+5,y+2);
            }
        }
        void Showroom(int x,int y,int width,int height,bool twoRows)
        {
            Room(x,y,width,height,"showroom_tile"); Object("reception_desk",x+1,y+1); Object("waiting_sofa",x+5,y+1); Object("potted_plant",x+width-2,y+1);
            for(int col=x+2;col+3<x+width-1;col+=8)
            {
                Add(new PlaceStallCommand(0,new(col,y+6),GridRotation.R0));
                if(twoRows) Add(new PlaceStallCommand(0,new(col,y+16),GridRotation.R180));
            }
            Add(new BuildEdgesCommand(0, EdgeCoord.Between(new(x+1,y+height), new(x+width/2-2,y+height)), EdgeKind.Window));
        }
        Add(new PaintFloorCommand(0,sim.World.LotBounds,"asphalt"));
        int used, fresh, sales, porters, techs;
        if(layout == ScenarioLayout.UsedLot)
        {
            Showroom(8,6,18,12,false); Office(28,6); Break(8,20); Restroom(20,20); Bay(40,6,12,false,0); Parts(40,20,12,3);
            for(int x=8;x<=36;x+=4) Add(new PlaceStallCommand(0,new(x,29),GridRotation.R180));
            used=8; fresh=0; sales=porters=techs=1;
        }
        else if(layout == ScenarioLayout.MixedDealer)
        {
            Showroom(8,6,32,18,false); Office(42,6); Office(52,6); Break(42,16); Restroom(54,16);
            Bay(64,6,10,true,1); Bay(76,6,10,true,2); Parts(64,20,22,6);
            foreach(int y in new[]{32,46}) for(int x=8;x<=83;x+=5) Add(new PlaceStallCommand(0,new(x,y),GridRotation.R180));
            used=18; fresh=8; sales=3; porters=2; techs=2;
        }
        else
        {
            Showroom(8,6,48,24,true); Office(60,6); Office(72,6); Office(84,6); Break(60,17,16); Restroom(78,17); Parts(60,30,30,9);
            // Staff rooms right behind the big showroom too, so salespeople aren't walking the whole lot for lunch.
            Restroom(36,32); Break(44,32);
            for(int row=0;row<2;row++) for(int col=0;col<3;col++) Bay(94+10*col,6+15*row,9,true,col);
            foreach(int y in new[]{44,56,68,78}) for(int x=8;x<=120;x+=4) Add(new PlaceStallCommand(0,new(x,y),GridRotation.R180));
            used=36; fresh=24; sales=6; porters=3; techs=6;
        }
        Object("lot_sign",5,sim.World.LotBounds.Bottom-2);
        sim.RunFree(commands);
        // Light poles go wherever the build rules allow: never on a stall or in front of a door.
        var poles = new List<ISimCommand>();
        for(int x=6;x<sim.World.LotBounds.Right-2;x+=16)
            foreach(int y in new[]{sim.World.LotBounds.Bottom-1,sim.World.LotBounds.Bottom-8,sim.World.LotBounds.Y+1})
                if(BuildRules.PlaceObject(sim,0,"light_pole",new(x,y),GridRotation.R0,free:true).Ok)
                { poles.Add(new PlaceObjectCommand(0,"light_pole",new(x,y),GridRotation.R0)); break; }
        sim.RunFree(poles);
        void Hire(string role,int count)
        {
            for(int i=0;i<count;i++)
            {
                if(!sim.State.Candidates.Any(c=>c.Role==role)) StaffPayroll.PostCandidates(sim);
                var candidate=sim.State.Candidates.Where(c=>c.Role==role).OrderByDescending(c=>c.Skill).First();
                var result=new HireCommand(candidate.Id).Execute(sim);
                if(!result.Succeeded) throw new InvalidOperationException(result.Error);
            }
        }
        Hire("salesperson",sales); Hire("porter",porters); Hire("recon_tech",techs);
        var lineup=sim.CurrentFactoryLineup();
        for(int i=0;i<fresh;i++)
        {
            var result=new OrderNewCarCommand(lineup[(i * 7) % lineup.Count].Id).Execute(sim);
            if(!result.Succeeded) throw new InvalidOperationException(result.Error);
        }
        for(int i=0;i<used;i++)
        {
            var car=CarFactory.Create(sim.Content,sim.State.Catalog,sim.State.Random,sim.State.NewId(),sim.Clock.CurrentDate.Year);
            long cost=sim.Guide.AuctionWholesale(car);
            if(cost>sim.Ledger.FloorplanAvailable) throw new InvalidOperationException("Scenario stock exceeds the car-loan limit.");
            sim.AcquireCar(car,cost,"starting inventory");
        }
        sim.State.Reputation = layout == ScenarioLayout.UsedLot ? .5 : layout == ScenarioLayout.MixedDealer ? .7 : .85;
    }
}
