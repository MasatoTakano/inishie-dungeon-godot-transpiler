package
{
   import flash.display.Sprite;

   [Embed(source="/_assets/assets.swf", symbol="symbol62")]
   public class Glow extends Sprite
   {
      public function Glow()
      {
         super();
      }

      public function lift() : void
      {
         this.z = 5;
      }
   }
}
