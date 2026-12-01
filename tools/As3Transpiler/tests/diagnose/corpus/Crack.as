package
{
   import flash.display.Sprite;

   public class Crack extends Sprite
   {
      public var depth:int = 9;

      public function Crack()
      {
         super();
      }

      public function widen() : void
      {
         switch(this.depth)
         {
            case 9:
               this.depth = 8;
         }
      }
   }
}
