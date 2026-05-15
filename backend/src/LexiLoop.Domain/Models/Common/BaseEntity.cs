using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace LexiLoop.Domain.Model.Common
{
    public class BaseEntity
    {
        public Guid Id { get; protected set; }
    }
}