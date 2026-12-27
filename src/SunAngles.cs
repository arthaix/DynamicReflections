using System;

namespace ArthaixGlass {
// World axes: Y points up. At zero yaw the sun is on +Z; positive yaw turns toward +X.
internal struct SunAngles {
    const double Rad=Math.PI/180;
    public float yaw,elevation;
    public SunAngles(float yaw,float elevation){this.yaw=yaw;this.elevation=elevation;}
    public void Direction(out float x,out float y,out float z){
        // PlanetarySystem.LookAt uses world up. Keep a horizontal component at both poles.
        double pitch=Math.Max(-89.999,Math.Min(89.999,elevation))*Rad;
        double angle=(yaw==360?0:yaw)*Rad;
        x=(float)(Math.Sin(angle)*Math.Cos(pitch));
        y=(float)Math.Sin(pitch);
        z=(float)(Math.Cos(angle)*Math.Cos(pitch));
    }
    public static SunAngles From(float x,float y,float z){
        double yaw=Math.Atan2(x,z)/Rad;
        double pitch=Math.Atan2(y,Math.Sqrt((double)x*x+(double)z*z))/Rad;
        return new SunAngles((float)(yaw<0?yaw+360:yaw),(float)pitch);
    }
}
}
