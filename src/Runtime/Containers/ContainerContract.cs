using System;
using System.Collections.Generic;

namespace Appegy.Storage
{
    internal sealed class ContainerContract<TRoot> : ContextTypeSerializer<TRoot>
    {
        internal override bool RequiresRuntimeBinding => true;
        public override bool Equals(
            TRoot? first,
            TRoot? second
        )
        {
            if (first is null)
                return second is null;
            return second is not null && EqualityComparer<TRoot>.Default.Equals(first, second);
        }

        public override TRoot ReadFrom(StorageReader reader)
        {
            throw new InvalidOperationException("Bind a container adapter before reading.");
        }

        public override void WriteTo(
            StorageWriter writer,
            TRoot value
        )
        {
            throw new InvalidOperationException("Bind a container adapter before writing.");
        }
    }
}