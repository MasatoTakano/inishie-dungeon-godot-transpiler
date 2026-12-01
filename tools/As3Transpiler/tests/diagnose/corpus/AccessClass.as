package
{
   import flash.display.Sprite;
   import flash.net.URLVariables;

   public class AccessClass extends Sprite
   {
      public var port:int = 81;

      public function AccessClass()
      {
         super();
      }

      public function send() : void
      {
         var _loc1_:URLVariables = new URLVariables();
         _loc1_.mode = 2;
         _loc1_.port = temp2;
      }
   }
}
