namespace Switch;

// One budget per slot. A burst of frames during reconnect must not reset it.
sealed class Recovery
{
    public int Failures {get; private set;}
    public long RetryAt {get; private set;}
    long? healthySince;
    long? stalledSince;
    public void Reset(){
        Failures=0; RetryAt=0;
        healthySince=stalledSince=null;
    }
    public bool CanLaunch(long now)=>Failures<=2 && now>=RetryAt;
    public void Failed(long now){
        healthySince=stalledSince=null;
        RetryAt=++Failures switch {1=>now+5000,2=>now+15000,_=>long.MaxValue};
    }
    public bool TimedOut(long now,bool ready,bool filtering,bool paused){
        if(paused){stalledSince=healthySince=null;return false;}
        if(ready){
            stalledSince=null;
            healthySince??=now;
            if(now-healthySince>=60000)Reset();
            return false;
        }
        healthySince=null;
        stalledSince??=now;
        return now-stalledSince >= (filtering?240000:30000);
    }
}
