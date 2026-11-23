import { Truck } from "lucide-react";

/** The application's brand: the blue square with the truck icon and the name. */
export function Brand({ className }: { className?: string }) {
  return (
    <div className={className ? `brand ${className}` : "brand"}>
      <span className="brand__logo" aria-hidden="true">
        <Truck />
      </span>
      <span className="brand__name">
        Transport<span>Manager</span>
      </span>
    </div>
  );
}
