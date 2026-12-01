package
{
   import flash.display.MovieClip;

   public class Drum extends MovieClip
   {
      public var beats:int = 2;

      public function Drum()
      {
         super();
      }

      public function strike() : void
      {
         this.gotoAndStop(3);
      }
   }
}
