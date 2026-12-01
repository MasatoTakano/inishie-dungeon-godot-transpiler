package
{
   import flash.display.Sprite;

   public class Stick extends Sprite
   {
      public var drum:Drum;

      public function Stick()
      {
         super();
      }

      public function tap() : int
      {
         return this.drum.beats;
      }
   }
}
