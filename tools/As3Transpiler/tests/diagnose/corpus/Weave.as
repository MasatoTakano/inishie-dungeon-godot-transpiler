package
{
   import flash.display.Sprite;

   public class Weave extends Sprite
   {
      public var threads:Array;

      public var spool:*;

      public function Weave()
      {
         super();
      }

      public function count() : int
      {
         var _loc1_:int = this.threads.length;
         var _loc2_:int = this.spool.size;
         return _loc1_ + _loc2_;
      }
   }
}
