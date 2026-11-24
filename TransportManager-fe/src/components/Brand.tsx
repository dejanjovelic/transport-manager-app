import { Truck } from "lucide-react";
import { Link } from "react-router-dom";

interface BrandProps {
  className?: string;
  /**
   * Makes the brand a link to the home page (the top bar). Elsewhere it stays plain text
   * (docs/DESIGN.md, "Application frame").
   */
  homeLink?: boolean;
}

/** The application's brand: the blue square with the truck icon and the name. */
export function Brand({ className, homeLink }: BrandProps) {
  const classes = className ? `brand ${className}` : "brand";
  const content = (
    <>
      <span className="brand__logo" aria-hidden="true">
        <Truck />
      </span>
      <span className="brand__name">
        Transport<span>Manager</span>
      </span>
    </>
  );

  if (homeLink) {
    return (
      <Link to="/" className={classes} aria-label="TransportManager – Početna stranica">
        {content}
      </Link>
    );
  }
  return <div className={classes}>{content}</div>;
}
