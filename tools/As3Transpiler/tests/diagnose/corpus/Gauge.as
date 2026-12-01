package
{
   import flash.display.BitmapData;
   import flash.display.Sprite;
   import flash.geom.Point;
   import flash.utils.getTimer;

   public class Gauge extends Sprite
   {
      public var mark:Point;

      public function Gauge()
      {
         super();
      }

      public function read() : Number
      {
         this.mark = new Point(3,4);
         var _loc1_:Number = this.mark.x;
         var _loc2_:Number = this.mark.y;
         var _loc3_:int = getTimer();
         var _loc4_:BitmapData = new BitmapData(2,2);
         _loc4_.setPixel(0,0,1);
         return _loc1_ + _loc2_ + _loc3_;
      }
   }
}
