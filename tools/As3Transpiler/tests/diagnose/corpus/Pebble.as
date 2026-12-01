package
{
   import flash.display.Sprite;

   public class Pebble extends Sprite
   {
      public var weight:int = 4;

      public function Pebble()
      {
         super();
      }

      public function heavier(param1:int) : int
      {
         return this.weight + param1;
      }

      public function mark(param1:int) : *
      {
         loose = param1;
         return loose;
      }
   }
}
