namespace Accord.Domain.Inventory;

public enum ArchitectureLayer : short { Technology = 1, ApplicationProcess = 2, Business = 3 }
public enum NodeKind : short { TechComponent = 1, UserApplication = 2, AutomatedProcess = 3, ManualProcess = 4, BusinessService = 5, BusinessCapability = 6 }
public enum EnvironmentType : short { Prod = 1, Staging = 2, Test = 3, Dev = 4 }
public enum LifecycleStage : short { Proposed = 0, Active = 1, Retiring = 2, Retired = 3 }
public enum CriticalityTier : short { Tier1MissionCritical = 1, Tier2High = 2, Tier3Moderate = 3, Tier4Low = 4 }
public enum VisibilityTier : short { Restricted = 0, Internal = 1, Public = 2 }
public enum HealthStatus : short { Healthy = 0, Degraded = 1, Outage = 2 }
public enum DataClassification : short { Public = 0, Internal = 1, Confidential = 2, Restricted = 3 }
public enum NodeAccessLevel : short { Reference = 1, Read = 2, Write = 3, Owner = 4 }
public enum NodeOwnerType : short { Technical = 1, Business = 2 }
