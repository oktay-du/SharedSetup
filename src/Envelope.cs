using System.Text;
namespace SharedSetup;

// Authenticode adds a PE certificate table and may align the end of the image.
// This view keeps the ZIP end marker in range. Trust is checked separately by Windows.
sealed class Envelope(FileStream data,long length):Stream
{
    public override bool CanRead=>true;
    public override bool CanWrite=>false;
    public override bool CanSeek=>true;
    public override long Length=>length;
    public override long Position{get=>data.Position;set{Safe.Check(value>=0&&value<=length);data.Position=value;}}
    public override void Flush(){}
    public override int Read(byte[] buffer,int offset,int count)=>data.Read(buffer,offset,(int)Math.Min(count,length-Position));
    public override long Seek(long offset,SeekOrigin origin){
        Position=checked(offset+(origin==SeekOrigin.End?length:origin==SeekOrigin.Current?Position:0));
        return Position;
    }
    public override void SetLength(long value)=>throw new NotSupportedException();
    public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    public static (long End,int Header,uint Checksum) ReadHeader(FileStream s){
        using var r=new BinaryReader(s,Encoding.ASCII,true);
        s.Position=60;
        int pe=r.ReadInt32();
        Safe.Check(pe>=64 && pe<64000);
        s.Position=pe;
        Safe.Check(r.ReadUInt32()==0x4550);
        int h=pe+24;
        s.Position=h;
        Safe.Check(r.ReadUInt16()==0x20b,"Requires PE32+");
        s.Position=h+64;uint checksum=r.ReadUInt32();
        s.Position=h+144;long pos=r.ReadUInt32(),size=r.ReadUInt32();
        if(pos==0&&size==0)return(s.Length,h,checksum);
        Safe.Check(pos>h+152 && pos%8==0 && size>=8 && pos+size==s.Length,"Invalid certificate table");
        return(pos,h,checksum);
    }
    public static long Locate(FileStream s,string tag){
        var (end,_,_)=ReadHeader(s);
        int maxPad=end==s.Length?0:7;
        var tail=new byte[tag.Length+maxPad];
        s.Position=end-tail.Length;
        s.ReadExactly(tail);
        for(int i=maxPad;i>=0;i--){
            if(Encoding.ASCII.GetString(tail,i,tag.Length)==tag)return end-maxPad+i;
            if(tail[i+tag.Length-1]!=0)break;
        }
        return -1;
    }
}
