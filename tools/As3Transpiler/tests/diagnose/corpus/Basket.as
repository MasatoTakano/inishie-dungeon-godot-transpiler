package
{
   import flash.display.Sprite;

   public class Basket extends Sprite
   {
      public var items:Array;

      public function Basket()
      {
         super();
      }

      public function size() : int
      {
         return this.items.length;
      }
   }
}
