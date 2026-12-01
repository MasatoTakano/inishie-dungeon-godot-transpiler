package
{
   import flash.display.Sprite;

   public class Cairn extends Sprite
   {
      public var top:Pebble;

      public function Cairn()
      {
         super();
      }

      public function stack() : int
      {
         this.top = new Pebble();
         return this.top.heavier(2);
      }
   }
}
