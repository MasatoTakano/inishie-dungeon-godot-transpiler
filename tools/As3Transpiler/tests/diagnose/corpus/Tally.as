package
{
   public class Tally
   {
      public var limit:int = 40;

      public function grow(param1:int) : int
      {
         var _loc2_:int = param1;
         _loc2_ += 3;
         if(_loc2_ += 3 > this.limit)
         {
            return 0;
         }
         return _loc2_;
      }

      public function tone() : String
      {
         return "low";
      }
   }
}
