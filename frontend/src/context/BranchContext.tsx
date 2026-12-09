/* eslint-disable react-refresh/only-export-components -- provider + hook intentionally co-located */
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from 'react';
import { getBranches } from '../api/services';
import type { Branch } from '../api/types';
import { getUserMessage } from '../api/errorMapping';

interface BranchContextValue {
  branches: Branch[];
  selectedBranch: Branch | null;
  selectedBranchId: string | null;
  selectBranch: (branchId: string) => void;
  isLoadingBranches: boolean;
  /** User-facing message when branches failed to load, else null. */
  branchError: string | null;
  reloadBranches: () => void;
}

const BranchContext = createContext<BranchContextValue | null>(null);

const STORAGE_KEY = 'sfl:selected-branch-id';

function readStoredBranchId(): string | null {
  try {
    return localStorage.getItem(STORAGE_KEY);
  } catch {
    return null;
  }
}

function storeBranchId(branchId: string): void {
  try {
    localStorage.setItem(STORAGE_KEY, branchId);
  } catch {
    // Storage unavailable (private mode, etc.) — selection still works in-memory.
  }
}

export function BranchProvider({ children }: { children: ReactNode }) {
  const [branches, setBranches] = useState<Branch[]>([]);
  const [selectedBranchId, setSelectedBranchId] = useState<string | null>(null);
  const [isLoadingBranches, setIsLoadingBranches] = useState(true);
  const [branchError, setBranchError] = useState<string | null>(null);
  const [reloadKey, setReloadKey] = useState(0);

  /* eslint-disable react-hooks/set-state-in-effect -- loading flags for the branch fetch lifecycle are intentional */
  useEffect(() => {
    let cancelled = false;
    setIsLoadingBranches(true);
    setBranchError(null);

    getBranches()
      .then((paged) => {
        if (cancelled) return;
        const loaded = paged.items;
        setBranches(loaded);
        setSelectedBranchId((current) => {
          if (current && loaded.some((b) => b.id === current)) return current;
          const stored = readStoredBranchId();
          if (stored && loaded.some((b) => b.id === stored)) return stored;
          return loaded[0]?.id ?? null;
        });
      })
      .catch((error: unknown) => {
        if (!cancelled) setBranchError(getUserMessage(error));
      })
      .finally(() => {
        if (!cancelled) setIsLoadingBranches(false);
      });

    return () => {
      cancelled = true;
    };
  }, [reloadKey]);
  /* eslint-enable react-hooks/set-state-in-effect */

  const selectBranch = useCallback((branchId: string) => {
    setSelectedBranchId(branchId);
    storeBranchId(branchId);
  }, []);

  const reloadBranches = useCallback(() => {
    setReloadKey((key) => key + 1);
  }, []);

  const value = useMemo<BranchContextValue>(() => {
    const selectedBranch =
      branches.find((b) => b.id === selectedBranchId) ?? branches[0] ?? null;
    return {
      branches,
      selectedBranch,
      selectedBranchId: selectedBranch?.id ?? null,
      selectBranch,
      isLoadingBranches,
      branchError,
      reloadBranches,
    };
  }, [branches, selectedBranchId, selectBranch, isLoadingBranches, branchError, reloadBranches]);

  return <BranchContext.Provider value={value}>{children}</BranchContext.Provider>;
}

export function useBranch(): BranchContextValue {
  const context = useContext(BranchContext);
  if (!context) {
    throw new Error('useBranch must be used within a BranchProvider');
  }
  return context;
}
